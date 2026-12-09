using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Inventory;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.Application.Services;

public interface IInventoryService
{
    Task<List<InventoryItemDto>> GetInventoryOverviewAsync();
    Task<List<InventoryItemDto>> GetLowStockItemsAsync();
    Task<Result<bool>> AdjustStockAsync(StockAdjustmentRequest request, string performedByName = "Admin", int? performedByUserId = null);
    Task<PagedResult<InventoryTransactionDto>> GetTransactionsAsync(int pageIndex = 1, int pageSize = 20, int? productId = null);
    Task<List<StockVerificationDto>> GetStockVerificationsAsync(StockVerificationStatus? status = null);
    Task<Result<StockVerificationDto>> ReviewStockVerificationAsync(int verificationId, ReviewStockVerificationRequest request, int reviewedByUserId, string reviewedByName);
}

public class InventoryService : IInventoryService
{
    private readonly IApplicationDbContext _context;
    private readonly INotificationService? _notificationService;

    public InventoryService(IApplicationDbContext context, INotificationService? notificationService = null)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task<List<InventoryItemDto>> GetInventoryOverviewAsync()
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .AsNoTracking()
            .ToListAsync();

        return products.Select(p =>
        {
            var totalVariantStock = p.Variants.Any() ? p.Variants.Sum(v => v.StockQuantity) : p.StockQuantity;
            var primaryImg = p.Images.FirstOrDefault(i => i.IsPrimary)?.ImageUrl ?? p.Images.FirstOrDefault()?.ImageUrl;

            return new InventoryItemDto
            {
                ProductId = p.Id,
                ProductName = p.Name,
                ProductSku = p.Sku,
                ImageUrl = primaryImg,
                CategoryName = p.Category?.Name ?? "Uncategorized",
                SellingPrice = p.Price,
                CostPrice = p.CostPrice,
                CurrentStock = totalVariantStock,
                LowStockThreshold = p.LowStockThreshold,
                Variants = p.Variants.Select(v => new InventoryVariantItemDto
                {
                    VariantId = v.Id,
                    VariantName = v.VariantName,
                    Sku = v.Sku,
                    CurrentStock = v.StockQuantity,
                    CostPrice = v.CostPrice,
                    Price = v.Price
                }).ToList()
            };
        }).OrderBy(i => i.CurrentStock).ToList();
    }

    public async Task<List<InventoryItemDto>> GetLowStockItemsAsync()
    {
        var all = await GetInventoryOverviewAsync();
        return all.Where(i => i.IsLowStock).ToList();
    }

    public async Task<Result<bool>> AdjustStockAsync(StockAdjustmentRequest request, string performedByName = "Admin", int? performedByUserId = null)
    {
        var product = await _context.Products
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == request.ProductId);

        if (product == null)
            return Result<bool>.Failure("Product not found.");

        // Stock change, audit row and verification entry commit together.
        await using var dbTransaction = await _context.Database.BeginTransactionAsync();

        int totalStockBefore = await StockOperations.GetTotalStockAsync(_context, product.Id);

        string targetName = product.Name;
        string targetSku = product.Sku;
        decimal sellingPrice = product.Price;
        string? variantName = null;
        int? variantId = null;

        if (request.ProductVariantId.HasValue && request.ProductVariantId.Value > 0)
        {
            var variant = product.Variants.FirstOrDefault(v => v.Id == request.ProductVariantId.Value);
            if (variant == null)
                return Result<bool>.Failure("Variant not found.");

            variantId = variant.Id;
            targetName = $"{product.Name} ({variant.VariantName})";
            targetSku = variant.Sku;
            sellingPrice = variant.Price;
            variantName = variant.VariantName;
        }

        // Atomic: applied relative to the current DB value, rejected if it would go below zero.
        var stockAfter = await StockOperations.TryApplyDeltaAsync(_context, product.Id, variantId, request.QuantityChange);
        if (stockAfter == null)
        {
            var current = await StockOperations.GetCurrentStockAsync(_context, product.Id, variantId);
            return Result<bool>.Failure($"Cannot reduce stock below 0. Current stock is {current}.");
        }

        int qtyAfter = stockAfter.Value;
        int qtyBefore = qtyAfter - request.QuantityChange;

        var reasonText = string.IsNullOrWhiteSpace(request.Reason) ? "Manual adjustment" : request.Reason.Trim();
        var now = DateTime.UtcNow;

        var transaction = new InventoryTransaction
        {
            ProductId = product.Id,
            ProductVariantId = variantId,
            TransactionType = request.ReasonType,
            QuantityChange = request.QuantityChange,
            QuantityAfter = qtyAfter,
            Reason = reasonText,
            PerformedByUserId = performedByUserId,
            PerformedByName = performedByName,
            CreatedAt = now
        };

        _context.InventoryTransactions.Add(transaction);

        // When an admin restocks or adds positive stock, queue a verification for the Sales team
        if (request.QuantityChange > 0)
        {
            _context.StockVerifications.Add(new StockVerification
            {
                VerificationType = "Restock",
                ProductId = product.Id,
                ProductVariantId = variantId,
                ProductName = product.Name,
                VariantName = variantName,
                Sku = targetSku,
                SellingPrice = sellingPrice,
                QuantitySubmitted = request.QuantityChange,
                PreviousStock = qtyBefore,
                NewStock = qtyAfter,
                AdminNotes = reasonText,
                SubmittedByUserId = performedByUserId,
                SubmittedByName = performedByName,
                SubmittedAt = now,
                Status = StockVerificationStatus.Pending,
                CreatedAt = now
            });
        }

        await _context.SaveChangesAsync();
        await dbTransaction.CommitAsync();

        if (_notificationService != null)
        {
            if (request.QuantityChange > 0)
            {
                await _notificationService.NotifyRoleAsync(
                    "Sales",
                    $"Verify Restock: {targetName}",
                    $"{performedByName} added +{request.QuantityChange} units (New stock: {qtyAfter}). Please accept or deny.",
                    "Info",
                    "Verification",
                    "/sales/verifications");
            }

            int totalStockAfter = await StockOperations.GetTotalStockAsync(_context, product.Id);

            await _notificationService.NotifyLowStockAndCustomerInterestsAsync(
                product.Id,
                targetName,
                product.Slug,
                totalStockAfter,
                product.LowStockThreshold,
                wasOutOfStock: totalStockBefore <= 0);
        }

        return Result<bool>.Success(true, $"Stock for '{targetName}' adjusted by {request.QuantityChange}. New stock: {qtyAfter}");
    }

    public async Task<PagedResult<InventoryTransactionDto>> GetTransactionsAsync(int pageIndex = 1, int pageSize = 20, int? productId = null)
    {
        (pageIndex, pageSize) = Paging.Normalize(pageIndex, pageSize);
        var query = _context.InventoryTransactions
            .Include(t => t.Product)
            .Include(t => t.ProductVariant)
            .AsNoTracking()
            .AsQueryable();

        if (productId.HasValue && productId.Value > 0)
        {
            query = query.Where(t => t.ProductId == productId.Value);
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(t => new InventoryTransactionDto
        {
            Id = t.Id,
            ProductId = t.ProductId,
            ProductName = t.Product?.Name ?? "Unknown Product",
            ProductVariantId = t.ProductVariantId,
            VariantName = t.ProductVariant?.VariantName,
            TransactionType = t.TransactionType,
            QuantityChange = t.QuantityChange,
            QuantityAfter = t.QuantityAfter,
            Reason = t.Reason,
            PerformedByName = t.PerformedByName,
            OrderId = t.OrderId,
            CreatedAt = t.CreatedAt
        }).ToList();

        return new PagedResult<InventoryTransactionDto>(dtos, total, pageIndex, pageSize);
    }

    public async Task<List<StockVerificationDto>> GetStockVerificationsAsync(StockVerificationStatus? status = null)
    {
        var query = _context.StockVerifications.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(v => v.Status == status.Value);
        }

        var items = await query
            .OrderByDescending(v => v.SubmittedAt)
            .Take(100)
            .ToListAsync();

        return items.Select(MapVerificationToDto).ToList();
    }

    public async Task<Result<StockVerificationDto>> ReviewStockVerificationAsync(
        int verificationId,
        ReviewStockVerificationRequest request,
        int reviewedByUserId,
        string reviewedByName)
    {
        var verification = await _context.StockVerifications.FirstOrDefaultAsync(v => v.Id == verificationId);
        if (verification == null)
        {
            return Result<StockVerificationDto>.Failure("Verification entry not found.");
        }

        if (!request.Accepted && string.IsNullOrWhiteSpace(request.Comment))
        {
            return Result<StockVerificationDto>.Failure("A comment explaining what is wrong is required when denying a stock entry.");
        }

        verification.Status = request.Accepted ? StockVerificationStatus.Accepted : StockVerificationStatus.Denied;
        verification.ReviewedByUserId = reviewedByUserId;
        verification.ReviewedByName = reviewedByName;
        verification.ReviewedAt = DateTime.UtcNow;
        verification.ReviewComment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        verification.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        if (_notificationService != null)
        {
            var title = request.Accepted
                ? $"Stock Verified: {verification.ProductName}"
                : $"Stock Discrepancy: {verification.ProductName}";
            var msg = request.Accepted
                ? $"{reviewedByName} accepted +{verification.QuantitySubmitted} units ({verification.VerificationType})."
                : $"{reviewedByName} denied +{verification.QuantitySubmitted} units: \"{verification.ReviewComment}\"";

            await _notificationService.NotifyRoleAsync(
                "Admin",
                title,
                msg,
                request.Accepted ? "Success" : "Alert",
                "Verification",
                "/admin/inventory");
        }

        return Result<StockVerificationDto>.Success(
            MapVerificationToDto(verification),
            request.Accepted ? "Stock entry accepted." : "Stock entry denied with comment."
        );
    }

    private static StockVerificationDto MapVerificationToDto(StockVerification v) => new()
    {
        Id = v.Id,
        VerificationType = v.VerificationType,
        ProductId = v.ProductId,
        ProductVariantId = v.ProductVariantId,
        ProductName = v.ProductName,
        VariantName = v.VariantName,
        Sku = v.Sku,
        SellingPrice = v.SellingPrice,
        QuantitySubmitted = v.QuantitySubmitted,
        PreviousStock = v.PreviousStock,
        NewStock = v.NewStock,
        AdminNotes = v.AdminNotes,
        SubmittedByName = v.SubmittedByName,
        SubmittedAt = v.SubmittedAt,
        Status = v.Status,
        ReviewedByName = v.ReviewedByName,
        ReviewedAt = v.ReviewedAt,
        ReviewComment = v.ReviewComment
    };
}
