using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

public class OrderIdempotencyTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SameKeyTwice_SameUser_CreatesOneOrderAndDeductsOnce()
    {
        var productId = _db.SeedProduct(stock: 5);
        var userId = _db.SeedUser("owner@example.com");
        var key = Guid.NewGuid().ToString();

        OrderDto first, second;
        using (var ctx = _db.CreateContext())
            first = (await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, clientRequestId: key), userId)).Data!;
        using (var ctx = _db.CreateContext())
            second = (await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, clientRequestId: key), userId)).Data!;

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, _db.OrderCount());
        Assert.Equal(4, _db.ProductStock(productId));
    }

    [Fact]
    public async Task ParallelDoubleSubmit_CreatesExactlyOneOrder()
    {
        var productId = _db.SeedProduct(stock: 10);
        var key = Guid.NewGuid().ToString();

        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            using var ctx = _db.CreateContext();
            return await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, clientRequestId: key));
        }));
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.Succeeded, r.Message));
        Assert.Single(results.Select(r => r.Data!.Id).Distinct());
        Assert.Equal(1, _db.OrderCount());
        Assert.Equal(9, _db.ProductStock(productId));
    }

    [Fact]
    public async Task KeyReusedByDifferentUser_DoesNotReturnOtherUsersOrder()
    {
        var productId = _db.SeedProduct(stock: 5);
        var ownerId = _db.SeedUser("owner@example.com");
        var otherId = _db.SeedUser("other@example.com");
        var key = Guid.NewGuid().ToString();

        using (var ctx = _db.CreateContext())
        {
            var created = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "owner@example.com", clientRequestId: key), ownerId);
            Assert.True(created.Succeeded, created.Message);
        }

        using var ctx2 = _db.CreateContext();
        var reused = await new OrderService(ctx2).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "other@example.com", clientRequestId: key), otherId);

        Assert.False(reused.Succeeded);
        Assert.Null(reused.Data);
    }

    [Fact]
    public async Task OnlineKeyReusedForInStoreSale_DoesNotReturnOnlineOrder()
    {
        var productId = _db.SeedProduct(stock: 5);
        var key = Guid.NewGuid().ToString();

        using (var ctx = _db.CreateContext())
        {
            var created = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, clientRequestId: key));
            Assert.True(created.Succeeded, created.Message);
        }

        using var ctx2 = _db.CreateContext();
        var sale = await new OrderService(ctx2).CreateInStoreSaleAsync(new CreateInStoreSaleRequest
        {
            ClientRequestId = key,
            Items = new() { new CreateOrderItemDto { ProductId = productId, Quantity = 1 } }
        }, recordedByUserId: 99, recordedByName: "Sales");

        Assert.False(sale.Succeeded);
        Assert.Null(sale.Data);
    }

    [Fact]
    public void ClientRequestId_IsUniqueInDatabase()
    {
        using var ctx = _db.CreateContext();
        ctx.Orders.Add(new Order { OrderNumber = "LB-A", ClientRequestId = "dup-key" });
        ctx.Orders.Add(new Order { OrderNumber = "LB-B", ClientRequestId = "dup-key" });

        Assert.Throws<DbUpdateException>(() => ctx.SaveChanges());
    }
}
