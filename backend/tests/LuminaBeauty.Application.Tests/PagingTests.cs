using LuminaBeauty.Application.DTOs.Products;
using LuminaBeauty.Application.Services;

namespace LuminaBeauty.Application.Tests;

public class PagingTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Orders_HugePageSize_IsCapped()
    {
        using var ctx = _db.CreateContext();
        var page = await new OrderService(ctx).GetOrdersAsync(pageIndex: 1, pageSize: 1_000_000);
        Assert.Equal(100, page.PageSize);
    }

    [Fact]
    public async Task Orders_ZeroOrNegativePaging_IsNormalised()
    {
        using var ctx = _db.CreateContext();
        var page = await new OrderService(ctx).GetOrdersAsync(pageIndex: 0, pageSize: -5);
        Assert.Equal(1, page.PageIndex);
        Assert.Equal(1, page.PageSize);
    }

    [Fact]
    public async Task InStoreSales_HugePageSize_IsCapped()
    {
        using var ctx = _db.CreateContext();
        var page = await new OrderService(ctx).GetInStoreSalesAsync(pageIndex: -1, pageSize: 5000);
        Assert.Equal(1, page.PageIndex);
        Assert.Equal(100, page.PageSize);
    }

    [Fact]
    public async Task InventoryTransactions_HugePageSize_IsCapped()
    {
        using var ctx = _db.CreateContext();
        var page = await new InventoryService(ctx).GetTransactionsAsync(pageIndex: 1, pageSize: 5000);
        Assert.Equal(100, page.PageSize);
    }

    [Fact]
    public async Task Products_HugePageSize_IsCapped()
    {
        using var ctx = _db.CreateContext();
        var page = await new ProductService(ctx).GetProductsAsync(new ProductFilterParams { PageIndex = 1, PageSize = 5000 });
        Assert.Equal(100, page.PageSize);
    }
}
