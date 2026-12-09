using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.Application.Tests;

public class PaymentStatusTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("CashOnDelivery")]
    [InlineData("Telebirr")]
    [InlineData("CBEBirr")]
    public async Task OnlineOrder_StartsWithPaymentPending(string method)
    {
        var productId = _db.SeedProduct(stock: 5);
        var request = TestDatabase.OrderFor(productId);
        request.PaymentMethod = method;

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateOrderAsync(request);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(PaymentStatus.Pending, result.Data!.PaymentStatus);
    }

    [Fact]
    public async Task InStoreSale_IsPaid()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctx = _db.CreateContext();
        var result = await new OrderService(ctx).CreateInStoreSaleAsync(new CreateInStoreSaleRequest
        {
            Items = new() { new CreateOrderItemDto { ProductId = productId, Quantity = 1 } }
        }, 1, "Sales");

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(PaymentStatus.Paid, result.Data!.PaymentStatus);
    }

    [Fact]
    public async Task Admin_CanMarkOnlineOrderPaid()
    {
        var productId = _db.SeedProduct(stock: 5);
        int orderId;
        using (var ctx = _db.CreateContext())
            orderId = (await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId))).Data!.Id;

        using var ctx2 = _db.CreateContext();
        var updated = await new OrderService(ctx2).UpdateOrderStatusAsync(orderId, new UpdateOrderStatusRequest
        {
            Status = OrderStatus.Processing,
            PaymentStatus = PaymentStatus.Paid
        });

        Assert.True(updated.Succeeded, updated.Message);
        Assert.Equal(PaymentStatus.Paid, updated.Data!.PaymentStatus);
    }
}
