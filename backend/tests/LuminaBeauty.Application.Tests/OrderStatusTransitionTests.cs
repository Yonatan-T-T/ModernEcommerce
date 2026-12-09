using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.Application.Tests;

public class OrderStatusTransitionTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private async Task<(int OrderId, int ProductId)> PlaceOrderAsync(int stock = 5, int qty = 2)
    {
        var productId = _db.SeedProduct(stock);
        using var ctx = _db.CreateContext();
        var created = await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: qty));
        Assert.True(created.Succeeded, created.Message);
        Assert.Equal(OrderStatus.Processing, created.Data!.Status);
        return (created.Data.Id, productId);
    }

    private async Task<Common.Result<OrderDto>> SetStatusAsync(int orderId, OrderStatus status, string? tracking = null)
    {
        using var ctx = _db.CreateContext();
        return await new OrderService(ctx).UpdateOrderStatusAsync(orderId, new UpdateOrderStatusRequest { Status = status, TrackingNumber = tracking });
    }

    [Fact]
    public async Task CancelledOrder_CannotBeReactivated_AndStockStaysConsistent()
    {
        var (orderId, productId) = await PlaceOrderAsync(stock: 5, qty: 2);
        Assert.True((await SetStatusAsync(orderId, OrderStatus.Cancelled)).Succeeded);
        Assert.Equal(5, _db.ProductStock(productId));

        var reactivate = await SetStatusAsync(orderId, OrderStatus.Processing);

        Assert.False(reactivate.Succeeded);
        Assert.Equal(5, _db.ProductStock(productId));
        using var ctx = _db.CreateContext();
        Assert.Equal(OrderStatus.Cancelled, ctx.Orders.Single(o => o.Id == orderId).Status);
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Processing)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task DeliveredOrder_IsTerminal(OrderStatus target)
    {
        var (orderId, productId) = await PlaceOrderAsync(stock: 5, qty: 2);
        Assert.True((await SetStatusAsync(orderId, OrderStatus.Delivered)).Succeeded);

        var result = await SetStatusAsync(orderId, target);

        Assert.False(result.Succeeded);
        Assert.Equal(3, _db.ProductStock(productId));
    }

    [Fact]
    public async Task ShippedOrder_CannotBeCancelled()
    {
        var (orderId, productId) = await PlaceOrderAsync(stock: 5, qty: 2);
        Assert.True((await SetStatusAsync(orderId, OrderStatus.Shipped)).Succeeded);

        var result = await SetStatusAsync(orderId, OrderStatus.Cancelled);

        Assert.False(result.Succeeded);
        Assert.Equal(3, _db.ProductStock(productId));
    }

    [Fact]
    public async Task ShippedOrder_CannotGoBackToProcessing()
    {
        var (orderId, _) = await PlaceOrderAsync();
        Assert.True((await SetStatusAsync(orderId, OrderStatus.Shipped)).Succeeded);

        Assert.False((await SetStatusAsync(orderId, OrderStatus.Processing)).Succeeded);
    }

    [Fact]
    public async Task HappyPath_ProcessingToShippedToDelivered_Succeeds()
    {
        var (orderId, _) = await PlaceOrderAsync();

        var shipped = await SetStatusAsync(orderId, OrderStatus.Shipped, tracking: "TRK-1");
        Assert.True(shipped.Succeeded, shipped.Message);
        Assert.NotNull(shipped.Data!.ShippedAt);

        var delivered = await SetStatusAsync(orderId, OrderStatus.Delivered);
        Assert.True(delivered.Succeeded, delivered.Message);
        Assert.NotNull(delivered.Data!.DeliveredAt);
    }

    [Fact]
    public async Task SameStatus_AllowsUpdatingTrackingNumber()
    {
        var (orderId, _) = await PlaceOrderAsync();
        Assert.True((await SetStatusAsync(orderId, OrderStatus.Shipped)).Succeeded);

        var update = await SetStatusAsync(orderId, OrderStatus.Shipped, tracking: "TRK-NEW");

        Assert.True(update.Succeeded, update.Message);
        Assert.Equal("TRK-NEW", update.Data!.TrackingNumber);
    }

    [Fact]
    public async Task ProcessingOrder_CanBeCancelled_AndRestoresStock()
    {
        var (orderId, productId) = await PlaceOrderAsync(stock: 5, qty: 2);

        var result = await SetStatusAsync(orderId, OrderStatus.Cancelled);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(5, _db.ProductStock(productId));
    }
}
