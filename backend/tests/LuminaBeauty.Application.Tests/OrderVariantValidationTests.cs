using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

public class OrderVariantValidationTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    /// <summary>Gives the parent product its own stock so a missing-variant order can't fail on stock instead.</summary>
    private void GiveParentStock(int productId)
    {
        using var ctx = _db.CreateContext();
        ctx.Products.Where(p => p.Id == productId).ExecuteUpdate(s => s.SetProperty(p => p.StockQuantity, 10));
    }

    private static CreateInStoreSaleRequest SaleFor(int productId, int? variantId) => new()
    {
        Items = new() { new CreateOrderItemDto { ProductId = productId, ProductVariantId = variantId, Quantity = 1 } }
    };

    [Fact]
    public async Task CreateOrder_InactiveVariant_IsRejected()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (5, false));

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantIds[1]));

        Assert.False(result.Succeeded);
        Assert.Equal(5, _db.VariantStock(variantIds[1]));
    }

    [Fact]
    public async Task InStoreSale_InactiveVariant_IsRejected()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (5, false));

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateInStoreSaleAsync(SaleFor(productId, variantIds[1]), 1, "Sales");

        Assert.False(result.Succeeded);
        Assert.Equal(5, _db.VariantStock(variantIds[1]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public async Task CreateOrder_ProductWithVariants_RequiresVariantSelection(int? variantId)
    {
        var (productId, _) = _db.SeedProductWithVariants((5, true));
        GiveParentStock(productId);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantId));

        Assert.False(result.Succeeded);
        Assert.Equal(0, _db.OrderCount());
        Assert.Equal(10, _db.ProductStock(productId));
    }

    [Fact]
    public async Task InStoreSale_ProductWithVariants_RequiresVariantSelection()
    {
        var (productId, _) = _db.SeedProductWithVariants((5, true));
        GiveParentStock(productId);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateInStoreSaleAsync(SaleFor(productId, null), 1, "Sales");

        Assert.False(result.Succeeded);
        Assert.Equal(0, _db.OrderCount());
        Assert.Equal(10, _db.ProductStock(productId));
    }

    [Fact]
    public async Task CreateOrder_VariantZeroOnSimpleProduct_IsTreatedAsNoVariant()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: 0));

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        Assert.Null(check.OrderItems.AsNoTracking().Single().ProductVariantId);
        Assert.Equal(4, _db.ProductStock(productId));
    }

    [Fact]
    public async Task CreateOrder_ActiveVariant_Succeeds_AndUsesVariantPrice()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (5, false));

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantIds[0]));

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(55m, result.Data!.Items.Single().UnitPrice);
        Assert.Equal(4, _db.VariantStock(variantIds[0]));
    }
}
