using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

public class CouponConcurrencyTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private int TimesUsed(int couponId)
    {
        using var ctx = _db.CreateContext();
        return ctx.Coupons.AsNoTracking().Single(c => c.Id == couponId).TimesUsed;
    }

    [Fact]
    public async Task UsageLimit_WithStaleCouponRead_IsNotExceeded()
    {
        var productId = _db.SeedProduct(stock: 10);
        var couponId = _db.SeedCoupon("ONCE", usageLimit: 1);

        using var ctxA = _db.CreateContext();
        await ctxA.Coupons.SingleAsync(c => c.Id == couponId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "b@example.com", couponCode: "ONCE"));
            Assert.True(first.Succeeded, first.Message);
        }

        var second = await new OrderService(ctxA).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "a@example.com", couponCode: "ONCE"));

        Assert.False(second.Succeeded);
        Assert.Equal(1, TimesUsed(couponId));
        Assert.Equal(9, _db.ProductStock(productId)); // rejected order's stock deduction rolled back
    }

    [Fact]
    public async Task UsageCount_WithStaleCouponRead_DoesNotLoseIncrements()
    {
        var productId = _db.SeedProduct(stock: 10);
        var couponId = _db.SeedCoupon("MANY", usageLimit: 10);

        using var ctxA = _db.CreateContext();
        await ctxA.Coupons.SingleAsync(c => c.Id == couponId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "b@example.com", couponCode: "MANY"));
            Assert.True(first.Succeeded, first.Message);
        }

        var second = await new OrderService(ctxA).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "a@example.com", couponCode: "MANY"));

        Assert.True(second.Succeeded, second.Message);
        Assert.Equal(2, TimesUsed(couponId));
    }

    [Fact]
    public async Task InStoreSale_UsageLimit_WithStaleCouponRead_IsNotExceeded()
    {
        var productId = _db.SeedProduct(stock: 10);
        var couponId = _db.SeedCoupon("POSONCE", usageLimit: 1);

        using var ctxA = _db.CreateContext();
        await ctxA.Coupons.SingleAsync(c => c.Id == couponId);

        using (var ctxB = _db.CreateContext())
        {
            var first = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, couponCode: "POSONCE"));
            Assert.True(first.Succeeded, first.Message);
        }

        var sale = await new OrderService(ctxA).CreateInStoreSaleAsync(new CreateInStoreSaleRequest
        {
            CouponCode = "POSONCE",
            Items = new() { new CreateOrderItemDto { ProductId = productId, Quantity = 1 } }
        }, recordedByUserId: 1, recordedByName: "Sales");

        Assert.False(sale.Succeeded);
        Assert.Equal(1, TimesUsed(couponId));
    }

    [Fact]
    public async Task CancellingOrder_WithStaleCouponRead_DoesNotLoseConcurrentUse()
    {
        var productId = _db.SeedProduct(stock: 10);
        var couponId = _db.SeedCoupon("SHARED", usageLimit: 10);

        int firstOrderId;
        using (var ctx = _db.CreateContext())
        {
            var first = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "first@example.com", couponCode: "SHARED"));
            Assert.True(first.Succeeded, first.Message);
            firstOrderId = first.Data!.Id;
        }
        Assert.Equal(1, TimesUsed(couponId));

        using var ctxA = _db.CreateContext();
        await ctxA.Coupons.SingleAsync(c => c.Id == couponId);

        using (var ctxB = _db.CreateContext())
        {
            var second = await new OrderService(ctxB).CreateOrderAsync(TestDatabase.OrderFor(productId, email: "second@example.com", couponCode: "SHARED"));
            Assert.True(second.Succeeded, second.Message);
        }

        var cancel = await new OrderService(ctxA).UpdateOrderStatusAsync(firstOrderId, new UpdateOrderStatusRequest { Status = OrderStatus.Cancelled });

        Assert.True(cancel.Succeeded, cancel.Message);
        Assert.Equal(1, TimesUsed(couponId)); // 1 + 1 - 1
    }
}
