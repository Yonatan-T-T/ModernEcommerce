using LuminaBeauty.Application.Services;

namespace LuminaBeauty.Application.Tests;

public class OrderStockTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task CreateOrder_DeductsStock_AndRecordsAuditTrail()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 2));

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(3, _db.ProductStock(productId));

        using var check = _db.CreateContext();
        var tx = Assert.Single(check.InventoryTransactions.Where(t => t.ProductId == productId));
        Assert.Equal(-2, tx.QuantityChange);
        Assert.Equal(3, tx.QuantityAfter);
    }

    [Fact]
    public async Task CreateOrder_RejectsQuantityAboveStock()
    {
        var productId = _db.SeedProduct(stock: 1);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 2));

        Assert.False(result.Succeeded);
        Assert.Equal(1, _db.ProductStock(productId));
        Assert.Equal(0, _db.OrderCount());
    }
}
