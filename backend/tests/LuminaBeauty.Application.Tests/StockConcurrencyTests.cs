using LuminaBeauty.Application.DTOs.Inventory;
using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

/// <summary>
/// Concurrency tests for stock. The "stale read" tests reproduce the race window
/// deterministically: context A has already loaded the row (as a concurrent request
/// would have), then context B changes stock, then A proceeds.
/// </summary>
public class StockConcurrencyTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task CreateOrder_WithStaleStockRead_DoesNotOversell()
    {
        var productId = _db.SeedProduct(stock: 1);

        using var ctxA = _db.CreateContext();
        await ctxA.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == productId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "b@example.com"));
            Assert.True(first.Succeeded, first.Message);
        }

        var second = await new OrderService(ctxA).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "a@example.com"));

        Assert.False(second.Succeeded);
        Assert.Equal(0, _db.ProductStock(productId));
        Assert.Equal(1, _db.OrderCount());
    }

    [Fact]
    public async Task CreateOrder_VariantWithStaleStockRead_DoesNotOversell()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((1, true));
        var variantId = variantIds[0];

        using var ctxA = _db.CreateContext();
        await ctxA.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == productId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantId, email: "b@example.com"));
            Assert.True(first.Succeeded, first.Message);
        }

        var second = await new OrderService(ctxA).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantId, email: "a@example.com"));

        Assert.False(second.Succeeded);
        Assert.Equal(0, _db.VariantStock(variantId));
        Assert.Equal(1, _db.OrderCount());
    }

    [Fact]
    public async Task CreateOrder_ParallelRequests_SellExactlyAvailableStock()
    {
        const int stock = 5;
        const int buyers = 12;
        var productId = _db.SeedProduct(stock: stock);

        var tasks = Enumerable.Range(0, buyers).Select(i => Task.Run(async () =>
        {
            using var ctx = _db.CreateContext();
            return await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, email: $"buyer{i}@example.com"));
        }));
        var results = await Task.WhenAll(tasks);

        Assert.Equal(stock, results.Count(r => r.Succeeded));
        Assert.Equal(0, _db.ProductStock(productId));
        Assert.Equal(stock, _db.OrderCount());
    }

    [Fact]
    public async Task InStoreSale_WithStaleStockRead_DoesNotOversell()
    {
        var productId = _db.SeedProduct(stock: 1);

        using var ctxA = _db.CreateContext();
        await ctxA.Products.Include(p => p.Variants).Include(p => p.Images).SingleAsync(p => p.Id == productId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId));
            Assert.True(first.Succeeded, first.Message);
        }

        var sale = new CreateInStoreSaleRequest
        {
            Items = new() { new CreateOrderItemDto { ProductId = productId, Quantity = 1 } }
        };
        var second = await new OrderService(ctxA).CreateInStoreSaleAsync(sale, recordedByUserId: 1, recordedByName: "Sales");

        Assert.False(second.Succeeded);
        Assert.Equal(0, _db.ProductStock(productId));
    }

    [Fact]
    public async Task AdjustStock_WithStaleStockRead_CannotDriveStockNegative()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctxA = _db.CreateContext();
        await ctxA.Products.Include(p => p.Variants).SingleAsync(p => p.Id == productId);

        using (var ctxB = _db.CreateContext())
        {
            var order = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 5));
            Assert.True(order.Succeeded, order.Message);
        }

        var adjust = await new InventoryService(ctxA).AdjustStockAsync(new StockAdjustmentRequest
        {
            ProductId = productId,
            QuantityChange = -3,
            ReasonType = InventoryTransactionType.DamageCorrection,
            Reason = "Damaged"
        });

        Assert.False(adjust.Succeeded);
        Assert.Equal(0, _db.ProductStock(productId));
    }

    [Fact]
    public async Task AdjustStock_WithStaleStockRead_DoesNotLoseConcurrentSale()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctxA = _db.CreateContext();
        await ctxA.Products.Include(p => p.Variants).SingleAsync(p => p.Id == productId);

        using (var ctxB = _db.CreateContext())
        {
            var order = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 2));
            Assert.True(order.Succeeded, order.Message);
        }

        var adjust = await new InventoryService(ctxA).AdjustStockAsync(new StockAdjustmentRequest
        {
            ProductId = productId,
            QuantityChange = 10,
            ReasonType = InventoryTransactionType.Restock,
            Reason = "Delivery"
        });

        Assert.True(adjust.Succeeded, adjust.Message);
        Assert.Equal(13, _db.ProductStock(productId)); // 5 - 2 + 10
    }

    [Fact]
    public async Task CancelOrder_TwiceWithStaleRead_RestoresStockOnlyOnce()
    {
        var productId = _db.SeedProduct(stock: 5);
        int orderId;
        using (var ctx = _db.CreateContext())
        {
            var created = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 2));
            Assert.True(created.Succeeded, created.Message);
            orderId = created.Data!.Id;
        }

        using var ctxA = _db.CreateContext();
        await ctxA.Orders.Include(o => o.Items).SingleAsync(o => o.Id == orderId);

        using (var ctxB = _db.CreateContext())
        {
            var cancel = await new OrderService(ctxB).UpdateOrderStatusAsync(orderId, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled });
            Assert.True(cancel.Succeeded, cancel.Message);
        }

        await new OrderService(ctxA).UpdateOrderStatusAsync(orderId, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled });

        Assert.Equal(5, _db.ProductStock(productId));
    }
}
