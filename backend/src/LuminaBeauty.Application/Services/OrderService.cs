using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;
using System.Text.Json;

namespace LuminaBeauty.Application.Services;

public interface IOrderService
{
    Task<Result<OrderDto>> CreateOrderAsync(CreateOrderRequest request, int? userId = null);
    Task<Result<OrderDto>> CreateInStoreSaleAsync(CreateInStoreSaleRequest request, int recordedByUserId, string recordedByName);
    Task<PagedResult<OrderDto>> GetInStoreSalesAsync(int pageIndex = 1, int pageSize = 20);
    Task<PagedResult<OrderDto>> GetOrdersAsync(int pageIndex = 1, int pageSize = 10, OrderStatus? status = null);
    Task<List<OrderDto>> GetUserOrdersAsync(int userId);
    Task<Result<OrderDto>> GetOrderByIdAsync(int orderId);
    Task<Result<OrderDto>> GetOrderByNumberAsync(string orderNumber);
    Task<Result<OrderDto>> UpdateOrderStatusAsync(int orderId, UpdateOrderStatusRequest request);
}

public class OrderService : IOrderService
{
    private readonly IApplicationDbContext _context;
    private readonly decimal _freeShippingThreshold;
    private readonly decimal _standardShippingFee;
    private readonly INotificationService? _notificationService;

    public OrderService(
        IApplicationDbContext context,
        StoreShippingSettings? shippingSettings = null,
        INotificationService? notificationService = null)
    {
        _context = context;
        _freeShippingThreshold = shippingSettings?.FreeShippingThreshold ?? 10000m;
        _standardShippingFee = shippingSettings?.StandardShippingFee ?? 400m;
        _notificationService = notificationService;
    }

    public static decimal CalculateShippingFee(decimal subTotal, int totalItems, decimal totalWeightGrams, decimal freeShippingThreshold = 10000m, decimal baseShippingFee = 400m)
    {
        if (totalItems <= 0 || subTotal > freeShippingThreshold)
        {
            return 0m;
        }

        decimal totalWeightKg = Math.Max(0m, totalWeightGrams) / 1000m;
        decimal rawFee = baseShippingFee + Math.Max(0, totalItems - 1) * 40m + totalWeightKg * 120m;
        decimal maxFee = Math.Max(baseShippingFee, 1000m);
        return Math.Round(Math.Clamp(rawFee, baseShippingFee, maxFee), 0, MidpointRounding.AwayFromZero);
    }

    public async Task<Result<OrderDto>> CreateOrderAsync(CreateOrderRequest request, int? userId = null)
    {
        if (request.Items == null || request.Items.Count == 0)
        {
            return Result<OrderDto>.Failure("An order must contain at least one item.");
        }

        if (InputSafety.ContainsDangerousMarkup(request.CustomerName) || InputSafety.ContainsDangerousMarkup(request.Notes))
        {
            return Result<OrderDto>.Failure("Order fields cannot contain HTML or script tags.");
        }

        // Everything below (stock deduction, coupon usage, order insert) commits or rolls back together.
        // Returning early without committing disposes the transaction, which rolls back any stock already deducted.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var clientRequestId = string.IsNullOrWhiteSpace(request.ClientRequestId) ? null : request.ClientRequestId.Trim();
        if (clientRequestId != null)
        {
            var existingOrder = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.ClientRequestId == clientRequestId);
            if (existingOrder != null)
            {
                // Only replay the original result to the same caller; never hand one customer's order to another.
                if (existingOrder.SalesChannel != "Online" || existingOrder.UserId != userId)
                {
                    return Result<OrderDto>.Failure("This checkout request id has already been used. Please refresh and try again.");
                }
                return Result<OrderDto>.Success(MapToDto(existingOrder), "Order already processed.");
            }
        }

        // Prevent overselling: stock is deducted atomically per line (see StockOperations)
        var orderItems = new List<OrderItem>();
        var inventorySnapshots = new List<(int ProductId, int? VariantId, int Quantity, int QtyAfter)>();
        decimal subTotal = 0;
        decimal totalCost = 0;
        int totalItems = 0;
        decimal totalWeightGrams = 0m;

        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
            {
                return Result<OrderDto>.Failure("Item quantity must be at least 1.");
            }

            var product = await _context.Products
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .FirstOrDefaultAsync(p => p.Id == item.ProductId);

            if (product == null)
            {
                return Result<OrderDto>.Failure($"Product with ID {item.ProductId} was not found.");
            }

            if (!product.IsActive)
            {
                return Result<OrderDto>.Failure($"Product '{product.Name}' is no longer available.");
            }

            decimal unitPrice = product.Price;
            decimal unitCost = product.CostPrice;
            string? variantName = null;
            ProductVariant? variant = null;

            if (item.ProductVariantId.HasValue && item.ProductVariantId.Value > 0)
            {
                variant = product.Variants.FirstOrDefault(v => v.Id == item.ProductVariantId.Value);
                if (variant == null)
                {
                    return Result<OrderDto>.Failure($"Selected variant for '{product.Name}' does not exist.");
                }

                if (!variant.IsActive)
                {
                    return Result<OrderDto>.Failure($"'{product.Name}' ({variant.VariantName}) is no longer available.");
                }

                unitPrice = variant.Price;
                unitCost = variant.CostPrice;
                variantName = variant.VariantName;
            }
            else if (product.Variants.Any())
            {
                // Variant products keep stock and price per variant; the parent's own fields must not be sold.
                return Result<OrderDto>.Failure($"Please select a shade or size for '{product.Name}'.");
            }

            var stockAfter = await StockOperations.TryApplyDeltaAsync(_context, product.Id, variant?.Id, -item.Quantity);
            if (stockAfter == null)
            {
                var available = await StockOperations.GetCurrentStockAsync(_context, product.Id, variant?.Id);
                var label = variant != null ? $"'{product.Name}' ({variant.VariantName})" : $"'{product.Name}'";
                return Result<OrderDto>.Failure($"Insufficient stock for {label}. Available: {available}, Requested: {item.Quantity}.");
            }
            inventorySnapshots.Add((product.Id, variant?.Id, item.Quantity, stockAfter.Value));

            subTotal += unitPrice * item.Quantity;
            totalCost += unitCost * item.Quantity;
            decimal unitWeightGrams = variant?.WeightGrams ?? product.WeightGrams;
            if (unitWeightGrams <= 0m) unitWeightGrams = 150m;
            totalItems += item.Quantity;
            totalWeightGrams += unitWeightGrams * item.Quantity;

            var primaryImg = product.Images.FirstOrDefault(i => i.IsPrimary)?.ImageUrl 
                             ?? product.Images.FirstOrDefault()?.ImageUrl;

            orderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                ProductVariantId = variant?.Id,
                ProductName = product.Name,
                VariantName = variantName,
                ProductImageUrl = primaryImg,
                UnitPrice = unitPrice,
                UnitCost = unitCost,
                Quantity = item.Quantity
            });
        }

        // Apply coupon discount if provided (enforce single use per customer)
        decimal discountAmount = 0;
        string? appliedCouponCode = null;
        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var normalizedCouponCode = request.CouponCode.Trim().ToUpperInvariant();
            var normalizedCustomerEmail = request.CustomerEmail.Trim().ToLowerInvariant();

            var alreadyUsedByUser = await _context.Orders.AnyAsync(o =>
                o.Status != OrderStatus.Cancelled &&
                o.CouponCode != null &&
                o.CouponCode.ToUpper() == normalizedCouponCode &&
                ((userId.HasValue && o.UserId == userId.Value) ||
                 o.CustomerEmail.ToLower() == normalizedCustomerEmail));

            if (alreadyUsedByUser)
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has already been used. Each promo code can only be used once per customer.");
            }

            var coupon = await _context.Coupons
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Code.ToUpper() == normalizedCouponCode && c.IsActive);

            if (coupon == null)
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' is invalid or inactive.");
            }

            if (coupon.ExpiryDate.HasValue && coupon.ExpiryDate.Value < DateTime.UtcNow)
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has expired.");
            }

            if (coupon.UsageLimit.HasValue && coupon.TimesUsed >= coupon.UsageLimit.Value)
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has reached its maximum usage limit.");
            }

            if (subTotal < coupon.MinimumSpend)
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' requires a minimum spend of {coupon.MinimumSpend:N2}.");
            }

            if (coupon.DiscountType == DiscountType.Percentage)
            {
                discountAmount = Math.Round(subTotal * (coupon.DiscountValue / 100m), 2);
                if (coupon.MaxDiscountAmount.HasValue && discountAmount > coupon.MaxDiscountAmount.Value)
                {
                    discountAmount = coupon.MaxDiscountAmount.Value;
                }
            }
            else
            {
                discountAmount = Math.Min(coupon.DiscountValue, subTotal);
            }

            if (!await TryConsumeCouponUseAsync(coupon.Id))
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has reached its maximum usage limit.");
            }
            appliedCouponCode = coupon.Code;
        }

        decimal shippingFee = CalculateShippingFee(subTotal, totalItems, totalWeightGrams, _freeShippingThreshold, _standardShippingFee);
        decimal totalAmount = Math.Max(0, subTotal - discountAmount) + shippingFee;
        decimal netProfit = (subTotal - discountAmount) - totalCost;

        var orderNumber = $"LB-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var order = new Order
        {
            OrderNumber = orderNumber,
            UserId = userId,
            CustomerName = request.CustomerName.Trim(),
            CustomerEmail = request.CustomerEmail.Trim().ToLowerInvariant(),
            CustomerPhone = request.CustomerPhone.Trim(),
            ShippingAddressJson = JsonSerializer.Serialize(request.ShippingAddress),
            Status = OrderStatus.Processing,
            PaymentStatus = PaymentStatus.Pending, // No gateway is called; an admin marks the order Paid once money arrives
            PaymentMethod = request.PaymentMethod,
            SubTotal = subTotal,
            DiscountAmount = discountAmount,
            CouponCode = appliedCouponCode,
            ShippingFee = shippingFee,
            TotalAmount = totalAmount,
            TotalCost = totalCost,
            NetProfit = netProfit,
            Notes = request.Notes,
            ClientRequestId = clientRequestId,
            CreatedAt = DateTime.UtcNow,
            Items = orderItems
        };

        _context.Orders.Add(order);

        // Record Inventory Transactions audit trail (QuantityAfter comes from the atomic update, not a stale read)
        foreach (var snap in inventorySnapshots)
        {
            order.InventoryTransactions.Add(new InventoryTransaction
            {
                ProductId = snap.ProductId,
                ProductVariantId = snap.VariantId,
                TransactionType = InventoryTransactionType.OrderPlacement,
                QuantityChange = -snap.Quantity,
                QuantityAfter = snap.QtyAfter,
                Reason = $"Order #{orderNumber} placed",
                PerformedByName = request.CustomerName,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        if (_notificationService != null)
        {
            await _notificationService.NotifyRoleAsync(
                "Admin",
                $"New Online Order #{order.OrderNumber}",
                $"{order.CustomerName} placed an order for {order.TotalAmount:N2}.",
                "Info",
                "Order",
                "/admin/orders");

            await NotifyLowStockForOrderItemsAsync(order.Items);
        }

        return await GetOrderByIdAsync(order.Id);
    }

    public async Task<Result<OrderDto>> CreateInStoreSaleAsync(CreateInStoreSaleRequest request, int recordedByUserId, string recordedByName)
    {
        if (request.Items == null || request.Items.Count == 0)
        {
            return Result<OrderDto>.Failure("A sale must contain at least one item.");
        }

        if (InputSafety.ContainsDangerousMarkup(request.CustomerName) || InputSafety.ContainsDangerousMarkup(request.Notes))
        {
            return Result<OrderDto>.Failure("Sale fields cannot contain HTML or script tags.");
        }

        // Stock deduction, coupon usage and the sale insert commit or roll back together.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var clientRequestId = string.IsNullOrWhiteSpace(request.ClientRequestId) ? null : request.ClientRequestId.Trim();
        if (clientRequestId != null)
        {
            var existingOrder = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.ClientRequestId == clientRequestId);
            if (existingOrder != null)
            {
                if (existingOrder.SalesChannel != "InStore" || existingOrder.RecordedByUserId != recordedByUserId)
                {
                    return Result<OrderDto>.Failure("This sale request id has already been used. Please refresh and try again.");
                }
                return Result<OrderDto>.Success(MapToDto(existingOrder), "In-store sale already processed.");
            }
        }

        var orderItems = new List<OrderItem>();
        decimal subTotal = 0;
        decimal totalCost = 0;
        var inventorySnapshots = new List<(int ProductId, int? VariantId, int Quantity, int QtyAfter)>();

        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
            {
                return Result<OrderDto>.Failure("Item quantity must be at least 1.");
            }

            var product = await _context.Products
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .FirstOrDefaultAsync(p => p.Id == item.ProductId);

            if (product == null)
            {
                return Result<OrderDto>.Failure($"Product with ID {item.ProductId} was not found.");
            }

            if (!product.IsActive)
            {
                return Result<OrderDto>.Failure($"Product '{product.Name}' is no longer available.");
            }

            decimal unitPrice = product.Price;
            decimal unitCost = product.CostPrice;
            string? variantName = null;
            ProductVariant? variant = null;

            if (item.ProductVariantId.HasValue && item.ProductVariantId.Value > 0)
            {
                variant = product.Variants.FirstOrDefault(v => v.Id == item.ProductVariantId.Value);
                if (variant == null)
                {
                    return Result<OrderDto>.Failure($"Selected variant for '{product.Name}' does not exist.");
                }

                if (!variant.IsActive)
                {
                    return Result<OrderDto>.Failure($"'{product.Name}' ({variant.VariantName}) is no longer available.");
                }

                unitPrice = variant.Price;
                unitCost = variant.CostPrice;
                variantName = variant.VariantName;
            }
            else if (product.Variants.Any())
            {
                // Variant products keep stock and price per variant; the parent's own fields must not be sold.
                return Result<OrderDto>.Failure($"Please select a shade or size for '{product.Name}'.");
            }

            var stockAfter = await StockOperations.TryApplyDeltaAsync(_context, product.Id, variant?.Id, -item.Quantity);
            if (stockAfter == null)
            {
                var available = await StockOperations.GetCurrentStockAsync(_context, product.Id, variant?.Id);
                var label = variant != null ? $"'{product.Name}' ({variant.VariantName})" : $"'{product.Name}'";
                return Result<OrderDto>.Failure($"Insufficient stock for {label}. Available: {available}, Requested: {item.Quantity}.");
            }
            int qtyAfter = stockAfter.Value;

            if (item.CustomUnitPrice.HasValue)
            {
                if (item.CustomUnitPrice.Value < 0)
                {
                    return Result<OrderDto>.Failure($"Sold unit price for '{product.Name}' cannot be negative.");
                }
                unitPrice = item.CustomUnitPrice.Value;
            }

            subTotal += unitPrice * item.Quantity;
            totalCost += unitCost * item.Quantity;
            inventorySnapshots.Add((product.Id, variant?.Id, item.Quantity, qtyAfter));

            var primaryImg = product.Images.FirstOrDefault(i => i.IsPrimary)?.ImageUrl
                             ?? product.Images.FirstOrDefault()?.ImageUrl;

            orderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                ProductVariantId = variant?.Id,
                ProductName = product.Name,
                VariantName = variantName,
                ProductImageUrl = primaryImg,
                UnitPrice = unitPrice,
                UnitCost = unitCost,
                Quantity = item.Quantity
            });
        }

        decimal discountAmount = 0;
        string? appliedCouponCode = null;
        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var normalizedCouponCode = request.CouponCode.Trim().ToUpperInvariant();
            var coupon = await _context.Coupons
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Code.ToUpper() == normalizedCouponCode && c.IsActive);

            if (coupon == null)
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' is invalid or inactive.");
            if (coupon.ExpiryDate.HasValue && coupon.ExpiryDate.Value < DateTime.UtcNow)
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has expired.");
            if (coupon.UsageLimit.HasValue && coupon.TimesUsed >= coupon.UsageLimit.Value)
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has reached its maximum usage limit.");
            if (subTotal < coupon.MinimumSpend)
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' requires a minimum spend of {coupon.MinimumSpend:N2}.");

            if (coupon.DiscountType == DiscountType.Percentage)
            {
                discountAmount = Math.Round(subTotal * (coupon.DiscountValue / 100m), 2);
                if (coupon.MaxDiscountAmount.HasValue && discountAmount > coupon.MaxDiscountAmount.Value)
                {
                    discountAmount = coupon.MaxDiscountAmount.Value;
                }
            }
            else
            {
                discountAmount = Math.Min(coupon.DiscountValue, subTotal);
            }

            if (!await TryConsumeCouponUseAsync(coupon.Id))
            {
                return Result<OrderDto>.Failure($"Promo code '{normalizedCouponCode}' has reached its maximum usage limit.");
            }
            appliedCouponCode = coupon.Code;
        }

        decimal totalAmount = Math.Max(0, subTotal - discountAmount);
        decimal netProfit = totalAmount - totalCost;

        var now = DateTime.UtcNow;
        var orderNumber = $"POS-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        var customerName = string.IsNullOrWhiteSpace(request.CustomerName) ? "Walk-in Customer" : request.CustomerName.Trim();
        var customerEmail = string.IsNullOrWhiteSpace(request.CustomerEmail) ? "walkin@luminabeauty.local" : request.CustomerEmail.Trim().ToLowerInvariant();
        var customerPhone = string.IsNullOrWhiteSpace(request.CustomerPhone) ? "In-Store" : request.CustomerPhone.Trim();

        var order = new Order
        {
            OrderNumber = orderNumber,
            UserId = null,
            CustomerName = customerName,
            CustomerEmail = customerEmail,
            CustomerPhone = customerPhone,
            ShippingAddressJson = JsonSerializer.Serialize(new CheckoutAddressDto
            {
                FullName = customerName,
                StreetAddress = "In-Store Purchase",
                City = "Boutique",
                State = "Store",
                PostalCode = "00000",
                Country = "In-Store",
                PhoneNumber = customerPhone
            }),
            Status = OrderStatus.Delivered,
            PaymentStatus = PaymentStatus.Paid,
            PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "Cash" : request.PaymentMethod.Trim(),
            SubTotal = subTotal,
            DiscountAmount = discountAmount,
            CouponCode = appliedCouponCode,
            ShippingFee = 0m,
            TotalAmount = totalAmount,
            TotalCost = totalCost,
            NetProfit = netProfit,
            Notes = request.Notes,
            SalesChannel = "InStore",
            RecordedByUserId = recordedByUserId,
            RecordedByName = recordedByName,
            ClientRequestId = clientRequestId,
            DeliveredAt = now,
            CreatedAt = now,
            Items = orderItems
        };

        _context.Orders.Add(order);

        foreach (var snap in inventorySnapshots)
        {
            order.InventoryTransactions.Add(new InventoryTransaction
            {
                ProductId = snap.ProductId,
                ProductVariantId = snap.VariantId,
                TransactionType = InventoryTransactionType.OrderPlacement,
                QuantityChange = -snap.Quantity,
                QuantityAfter = snap.QtyAfter,
                Reason = $"In-store sale #{orderNumber} recorded by {recordedByName}",
                PerformedByUserId = recordedByUserId,
                PerformedByName = recordedByName,
                CreatedAt = now
            });
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        if (_notificationService != null)
        {
            await _notificationService.NotifyRoleAsync(
                "Admin",
                $"In-Store Sale #{order.OrderNumber}",
                $"{recordedByName} recorded an in-store purchase for {order.TotalAmount:N2} ({order.PaymentMethod}).",
                "Success",
                "Order",
                "/admin/orders");

            await NotifyLowStockForOrderItemsAsync(order.Items);
        }

        return await GetOrderByIdAsync(order.Id);
    }

    public async Task<PagedResult<OrderDto>> GetInStoreSalesAsync(int pageIndex = 1, int pageSize = 20)
    {
        (pageIndex, pageSize) = Paging.Normalize(pageIndex, pageSize);
        var query = _context.Orders
            .Include(o => o.Items)
            .Where(o => o.SalesChannel == "InStore")
            .AsNoTracking();

        var totalCount = await query.CountAsync();
        var orders = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<OrderDto>(orders.Select(MapToDto).ToList(), totalCount, pageIndex, pageSize);
    }

    public async Task<PagedResult<OrderDto>> GetOrdersAsync(int pageIndex = 1, int pageSize = 10, OrderStatus? status = null)
    {
        (pageIndex, pageSize) = Paging.Normalize(pageIndex, pageSize);
        var query = _context.Orders
            .Include(o => o.Items)
            .AsNoTracking()
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var totalCount = await query.CountAsync();
        var orders = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = orders.Select(MapToDto).ToList();
        return new PagedResult<OrderDto>(dtos, totalCount, pageIndex, pageSize);
    }

    public async Task<List<OrderDto>> GetUserOrdersAsync(int userId)
    {
        var orders = await _context.Orders
            .Include(o => o.Items)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return orders.Select(MapToDto).ToList();
    }

    public async Task<Result<OrderDto>> GetOrderByIdAsync(int orderId)
    {
        var order = await _context.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null)
            return Result<OrderDto>.Failure("Order not found.");

        return Result<OrderDto>.Success(MapToDto(order));
    }

    public async Task<Result<OrderDto>> GetOrderByNumberAsync(string orderNumber)
    {
        var order = await _context.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber.ToLower() == orderNumber.Trim().ToLower());

        if (order == null)
            return Result<OrderDto>.Failure($"Order '{orderNumber}' was not found.");

        return Result<OrderDto>.Success(MapToDto(order));
    }

    public async Task<Result<OrderDto>> UpdateOrderStatusAsync(int orderId, UpdateOrderStatusRequest request)
    {
        var order = await _context.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null)
            return Result<OrderDto>.Failure("Order not found.");

        await using var transaction = await _context.Database.BeginTransactionAsync();

        // Work from the current database state, not whatever this context loaded earlier.
        await _context.Entry(order).ReloadAsync();

        if (!OrderStatusTransitions.CanTransition(order.Status, request.Status))
        {
            return Result<OrderDto>.Failure($"Cannot change order status from {order.Status} to {request.Status}.");
        }

        // If order is cancelled, return stock to inventory
        if (order.Status != OrderStatus.Cancelled && request.Status == OrderStatus.Cancelled)
        {
            // Claim the cancellation atomically: if another request cancelled this order in the
            // meantime, zero rows match and we must not restore stock a second time.
            var claimed = await _context.Orders
                .Where(o => o.Id == order.Id && o.Status != OrderStatus.Cancelled)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));
            if (claimed == 0)
            {
                return Result<OrderDto>.Failure("Order was already cancelled by another request.");
            }

            foreach (var item in order.Items)
            {
                var stockAfter = await StockOperations.TryApplyDeltaAsync(_context, item.ProductId, item.ProductVariantId, item.Quantity);
                if (stockAfter == null)
                {
                    continue; // product/variant no longer exists; nothing to restock
                }

                _context.InventoryTransactions.Add(new InventoryTransaction
                {
                    ProductId = item.ProductId,
                    ProductVariantId = item.ProductVariantId,
                    TransactionType = InventoryTransactionType.ReturnRestock,
                    QuantityChange = item.Quantity,
                    QuantityAfter = stockAfter.Value,
                    Reason = $"Order #{order.OrderNumber} cancelled",
                    PerformedByName = "Admin",
                    OrderId = order.Id,
                    CreatedAt = DateTime.UtcNow
                });
            }

            if (!string.IsNullOrWhiteSpace(order.CouponCode))
            {
                var code = order.CouponCode.ToUpper();
                await _context.Coupons
                    .Where(c => c.Code.ToUpper() == code && c.TimesUsed > 0)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.TimesUsed, c => c.TimesUsed - 1));
            }
        }

        order.Status = request.Status;
        if (request.PaymentStatus.HasValue)
            order.PaymentStatus = request.PaymentStatus.Value;

        if (!string.IsNullOrEmpty(request.TrackingNumber))
            order.TrackingNumber = request.TrackingNumber;

        if (request.Status == OrderStatus.Shipped && order.ShippedAt == null)
            order.ShippedAt = DateTime.UtcNow;

        if (request.Status == OrderStatus.Delivered && order.DeliveredAt == null)
            order.DeliveredAt = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(request.Notes))
            order.Notes = request.Notes;

        order.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        if (_notificationService != null && order.UserId.HasValue)
        {
            var trackingNote = !string.IsNullOrWhiteSpace(order.TrackingNumber)
                ? $" Tracking: {order.TrackingNumber}"
                : string.Empty;
            await _notificationService.NotifyUserAsync(
                order.UserId.Value,
                $"Order #{order.OrderNumber} Updated",
                $"Your order status is now {order.Status}.{trackingNote}",
                order.Status == OrderStatus.Cancelled ? "Warning" : "Info",
                "Order",
                $"/order-tracking/{order.OrderNumber}");
        }

        return Result<OrderDto>.Success(MapToDto(order), "Order updated successfully");
    }

    /// <summary>
    /// Atomically records one use of a coupon, only if it is still under its usage limit.
    /// Returns false (and changes nothing) when the limit has been reached concurrently.
    /// </summary>
    private async Task<bool> TryConsumeCouponUseAsync(int couponId)
    {
        var rows = await _context.Coupons
            .Where(c => c.Id == couponId && (c.UsageLimit == null || c.TimesUsed < c.UsageLimit))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.TimesUsed, c => c.TimesUsed + 1));
        return rows > 0;
    }

    private async Task NotifyLowStockForOrderItemsAsync(IEnumerable<OrderItem> items)
    {
        if (_notificationService == null) return;

        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Include(p => p.Variants)
            .Where(p => productIds.Contains(p.Id))
            .AsNoTracking()
            .ToListAsync();

        foreach (var p in products)
        {
            int totalStock = p.Variants.Any() ? p.Variants.Sum(v => v.StockQuantity) : p.StockQuantity;
            await _notificationService.NotifyLowStockAndCustomerInterestsAsync(
                p.Id,
                p.Name,
                p.Slug,
                totalStock,
                p.LowStockThreshold,
                wasOutOfStock: false);
        }
    }

    private static OrderDto MapToDto(Order o)
    {
        CheckoutAddressDto? address = null;
        try
        {
            if (!string.IsNullOrEmpty(o.ShippingAddressJson))
            {
                address = JsonSerializer.Deserialize<CheckoutAddressDto>(o.ShippingAddressJson);
            }
        }
        catch { }

        return new OrderDto
        {
            Id = o.Id,
            OrderNumber = o.OrderNumber,
            UserId = o.UserId,
            CustomerName = o.CustomerName,
            CustomerEmail = o.CustomerEmail,
            CustomerPhone = o.CustomerPhone,
            ShippingAddressJson = o.ShippingAddressJson,
            ShippingAddress = address,
            Status = o.Status,
            PaymentStatus = o.PaymentStatus,
            PaymentMethod = o.PaymentMethod,
            SubTotal = o.SubTotal,
            DiscountAmount = o.DiscountAmount,
            CouponCode = o.CouponCode,
            ShippingFee = o.ShippingFee,
            TotalAmount = o.TotalAmount,
            TotalCost = o.TotalCost,
            NetProfit = o.NetProfit,
            Notes = o.Notes,
            TrackingNumber = o.TrackingNumber,
            CreatedAt = o.CreatedAt,
            ShippedAt = o.ShippedAt,
            DeliveredAt = o.DeliveredAt,
            SalesChannel = o.SalesChannel,
            RecordedByUserId = o.RecordedByUserId,
            RecordedByName = o.RecordedByName,
            Items = o.Items.Select(i => new OrderItemDto
            {
                Id = i.Id,
                ProductId = i.ProductId,
                ProductVariantId = i.ProductVariantId,
                ProductName = i.ProductName,
                VariantName = i.VariantName,
                ProductImageUrl = i.ProductImageUrl,
                UnitPrice = i.UnitPrice,
                UnitCost = i.UnitCost,
                Quantity = i.Quantity
            }).ToList()
        };
    }
}
