using System.Security.Claims;
using System.Text.Json;
using LuminaBeauty.API.Controllers;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.DTOs.Common;
using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LuminaBeauty.Application.Tests;

/// <summary>
/// One customer must never receive another customer's personal details, and
/// customers must never receive cost prices.
/// </summary>
public class CustomerDataExposureTests
{
    private const int OwnerId = 7001;
    private const int StrangerId = 7002;
    private const string OrderNumber = "LB-20261201-ABC123";

    // Every value here is distinctive, so finding one in a response means it leaked.
    private static readonly string[] PersonalValues =
    {
        "Private Name", "private@example.com", "0911222333", "Private Street", "Private Apartment",
        "Private City", "Private State", "PRIV-9999", "Private Country", "Private Note", "Private Cashier", "7001", "7009"
    };

    [Theory]
    [InlineData(null, null)]
    [InlineData(StrangerId, "Customer")]
    [InlineData(StrangerId, "Sales")]
    public async Task Tracking_NonOwner_GetsStatusButNoPersonalDetails(int? userId, string? role)
    {
        var result = await Orders(userId, role).TrackOrderByNumber(OrderNumber);

        var order = OkOrder(result);
        Assert.Null(order.ShippingAddress);
        var json = JsonSerializer.Serialize(order);
        foreach (var value in PersonalValues)
        {
            Assert.DoesNotContain(value, json);
        }

        // The tracking page still needs these.
        Assert.Equal(OrderNumber, order.OrderNumber);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal("TRK-1", order.TrackingNumber);
        Assert.Equal(250m, order.TotalAmount);
        Assert.Single(order.Items);
        AssertNoFinancials(order);
    }

    [Fact]
    public async Task Tracking_Owner_StillSeesOwnDetails()
    {
        var order = OkOrder(await Orders(OwnerId, "Customer").TrackOrderByNumber(OrderNumber));

        Assert.Equal("Private Name", order.CustomerName);
        Assert.Equal("private@example.com", order.CustomerEmail);
        Assert.Equal("Private Street", order.ShippingAddress!.StreetAddress);
        AssertNoFinancials(order);
    }

    [Fact]
    public async Task Tracking_Admin_StillSeesEverything()
    {
        var order = OkOrder(await Orders(StrangerId, "Admin").TrackOrderByNumber(OrderNumber));

        Assert.Equal("Private Name", order.CustomerName);
        Assert.Equal("Private Street", order.ShippingAddress!.StreetAddress);
        Assert.Equal(90m, order.TotalCost);
    }

    [Theory]
    [InlineData("Customer")]
    [InlineData("Sales")]
    public async Task OrderById_NonOwner_IsForbidden(string role)
    {
        Assert.IsType<ForbidResult>(await Orders(StrangerId, role).GetOrderById(1));
    }

    [Theory]
    [InlineData(OwnerId, "Customer")]
    [InlineData(StrangerId, "Admin")]
    public async Task OrderById_OwnerAndAdmin_SeeTheOrder(int userId, string role)
    {
        var order = OkOrder(await Orders(userId, role).GetOrderById(1));

        Assert.Equal("Private Street", order.ShippingAddress!.StreetAddress);
    }

    [Theory]
    [InlineData("Customer", 0)]
    [InlineData("Sales", 0)]
    [InlineData("Admin", 40)]
    public async Task Cart_OnlyAdminSeesCostPrice(string role, int expectedCost)
    {
        var controller = WithUser(new UsersController(new FakeCustomerService()), OwnerId, role);

        foreach (var result in new[]
        {
            await controller.GetMyCart(),
            await controller.SyncMyCart(new List<SyncCartItemRequest>())
        })
        {
            var items = Assert.IsType<List<CartItemDto>>(Assert.IsType<OkObjectResult>(result).Value);
            var item = Assert.Single(items);
            Assert.Equal((decimal)expectedCost, item.CostPrice);
            Assert.Equal(100m, item.Price);
            Assert.Equal(2, item.Quantity);
        }
    }

    private static void AssertNoFinancials(OrderDto order)
    {
        Assert.Equal(0m, order.TotalCost);
        Assert.Equal(0m, order.NetProfit);
        Assert.All(order.Items, i => Assert.Equal(0m, i.UnitCost));
    }

    private static OrderDto OkOrder(IActionResult result)
    {
        var body = Assert.IsType<Result<OrderDto>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.NotNull(body.Data);
        return body.Data!;
    }

    private static OrdersController Orders(int? userId, string? role) =>
        WithUser(new OrdersController(new FakeOrderService()), userId, role);

    private static T WithUser<T>(T controller, int? userId, string? role) where T : ControllerBase
    {
        var identity = userId == null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()),
                new Claim(ClaimTypes.Role, role!)
            }, "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private sealed class FakeOrderService : IOrderService
    {
        private static Task<Result<OrderDto>> Order()
        {
            var address = new CheckoutAddressDto
            {
                FullName = "Private Name",
                StreetAddress = "Private Street",
                Apartment = "Private Apartment",
                City = "Private City",
                State = "Private State",
                PostalCode = "PRIV-9999",
                Country = "Private Country",
                PhoneNumber = "0911222333"
            };
            return Task.FromResult(Result<OrderDto>.Success(new OrderDto
            {
                Id = 1,
                OrderNumber = OrderNumber,
                UserId = OwnerId,
                CustomerName = "Private Name",
                CustomerEmail = "private@example.com",
                CustomerPhone = "0911222333",
                ShippingAddress = address,
                ShippingAddressJson = JsonSerializer.Serialize(address),
                Status = OrderStatus.Shipped,
                TrackingNumber = "TRK-1",
                TotalAmount = 250m,
                TotalCost = 90m,
                NetProfit = 160m,
                Notes = "Private Note",
                RecordedByUserId = 7009,
                RecordedByName = "Private Cashier",
                Items = new List<OrderItemDto> { new() { Id = 1, ProductName = "Serum", Quantity = 1, UnitCost = 90m } }
            }));
        }

        public Task<Result<OrderDto>> GetOrderByIdAsync(int orderId) => Order();
        public Task<Result<OrderDto>> GetOrderByNumberAsync(string orderNumber) => Order();

        public Task<Result<OrderDto>> CreateOrderAsync(CreateOrderRequest request, int? userId = null) => throw new NotSupportedException();
        public Task<Result<OrderDto>> CreateInStoreSaleAsync(CreateInStoreSaleRequest request, int recordedByUserId, string recordedByName) => throw new NotSupportedException();
        public Task<PagedResult<OrderDto>> GetInStoreSalesAsync(int pageIndex = 1, int pageSize = 20) => throw new NotSupportedException();
        public Task<PagedResult<OrderDto>> GetOrdersAsync(int pageIndex = 1, int pageSize = 10, OrderStatus? status = null) => throw new NotSupportedException();
        public Task<List<OrderDto>> GetUserOrdersAsync(int userId) => throw new NotSupportedException();
        public Task<Result<OrderDto>> UpdateOrderStatusAsync(int orderId, UpdateOrderStatusRequest request) => throw new NotSupportedException();
    }

    private sealed class FakeCustomerService : ICustomerService
    {
        private static Task<List<CartItemDto>> Cart() => Task.FromResult(new List<CartItemDto>
        {
            new() { ProductId = 1, Name = "Serum", Price = 100m, CostPrice = 40m, Quantity = 2, MaxStock = 5 }
        });

        public Task<List<CartItemDto>> GetUserCartAsync(int userId) => Cart();
        public Task<List<CartItemDto>> SyncUserCartAsync(int userId, List<SyncCartItemRequest> items) => Cart();

        public Task<List<CustomerDto>> GetAllCustomersAsync() => throw new NotSupportedException();
        public Task<List<int>> GetUserWishlistProductIdsAsync(int userId) => throw new NotSupportedException();
        public Task<Result<bool>> ToggleWishlistItemAsync(int userId, int productId) => throw new NotSupportedException();
    }
}
