using LuminaBeauty.Application.DTOs.Inventory;
using LuminaBeauty.Application.DTOs.Products;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

/// <summary>Editing or deleting a product must never rewrite stock or destroy stock/order history.</summary>
public class ProductEditStockTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    /// <summary>Builds an update request the way the admin form does: from the product as it was loaded.</summary>
    private UpdateProductRequest FormFor(int productId)
    {
        using var ctx = _db.CreateContext();
        var p = ctx.Products.Include(x => x.Variants).AsNoTracking().Single(x => x.Id == productId);
        return new UpdateProductRequest
        {
            Id = p.Id, Name = p.Name, Sku = p.Sku, Price = p.Price, CostPrice = p.CostPrice,
            CategoryId = p.CategoryId, BrandId = p.BrandId, StockQuantity = p.StockQuantity,
            LowStockThreshold = p.LowStockThreshold, IsActive = p.IsActive,
            Variants = p.Variants.Select(v => new CreateVariantRequest
            {
                Sku = v.Sku, VariantName = v.VariantName, Price = v.Price, CostPrice = v.CostPrice,
                StockQuantity = v.StockQuantity, IsActive = v.IsActive
            }).ToList()
        };
    }

    private async Task<Common.Result<ProductDto>> UpdateAsync(UpdateProductRequest request)
    {
        using var ctx = _db.CreateContext();
        return await new ProductService(ctx).UpdateProductAsync(request);
    }

    [Fact]
    public async Task UpdateProduct_WithStaleFormStock_DoesNotOverwriteSales()
    {
        var productId = _db.SeedProduct(stock: 10);
        var form = FormFor(productId); // admin opens the form: stock 10

        using (var ctx = _db.CreateContext())
            Assert.True((await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, quantity: 3))).Succeeded);

        form.Name = "Renamed Serum";
        var result = await UpdateAsync(form); // form still says 10

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(7, _db.ProductStock(productId));
    }

    [Fact]
    public async Task UpdateProduct_KeepsVariantIdsStockAndOrderHistory()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (8, true));
        var form = FormFor(productId);

        using (var ctx = _db.CreateContext())
            Assert.True((await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantIds[0]))).Succeeded);

        form.Variants[0].VariantName = "Shade 0 - Warm";
        var result = await UpdateAsync(form);

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        var variants = check.ProductVariants.AsNoTracking().Where(v => v.ProductId == productId).OrderBy(v => v.Id).ToList();
        Assert.Equal(variantIds, variants.Select(v => v.Id).ToArray());
        Assert.Equal("Shade 0 - Warm", variants[0].VariantName);
        Assert.Equal(4, variants[0].StockQuantity);
        Assert.Equal(8, variants[1].StockQuantity);
        Assert.Equal(variantIds[0], check.OrderItems.AsNoTracking().Single().ProductVariantId);
    }

    [Fact]
    public async Task UpdateProduct_MatchesVariantsByIdWhenGiven()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true));
        var form = FormFor(productId);
        form.Variants[0].Id = variantIds[0];
        form.Variants[0].Sku = "NEW-SKU-0";

        var result = await UpdateAsync(form);

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        var v = check.ProductVariants.AsNoTracking().Single(x => x.ProductId == productId);
        Assert.Equal(variantIds[0], v.Id);
        Assert.Equal("NEW-SKU-0", v.Sku);
        Assert.Equal(5, v.StockQuantity);
    }

    [Fact]
    public async Task UpdateProduct_RemovedVariantWithHistory_IsDeactivatedNotDeleted()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (5, true));
        using (var ctx = _db.CreateContext())
            Assert.True((await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId, variantId: variantIds[1]))).Succeeded);

        var form = FormFor(productId);
        form.Variants.RemoveAt(1);
        var result = await UpdateAsync(form);

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        var removed = check.ProductVariants.AsNoTracking().Single(v => v.Id == variantIds[1]);
        Assert.False(removed.IsActive);
    }

    [Fact]
    public async Task UpdateProduct_RemovedVariantWithoutHistory_IsDeleted()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((5, true), (5, true));
        var form = FormFor(productId);
        form.Variants.RemoveAt(1);

        var result = await UpdateAsync(form);

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        Assert.False(check.ProductVariants.Any(v => v.Id == variantIds[1]));
    }

    [Fact]
    public async Task UpdateProduct_NewVariant_GetsInitialStockWithAuditEntry()
    {
        var (productId, _) = _db.SeedProductWithVariants((5, true));
        var form = FormFor(productId);
        form.Variants.Add(new CreateVariantRequest { Sku = "BRAND-NEW", VariantName = "New Shade", Price = 60m, CostPrice = 25m, StockQuantity = 12 });

        var result = await UpdateAsync(form);

        Assert.True(result.Succeeded, result.Message);
        using var check = _db.CreateContext();
        var added = check.ProductVariants.AsNoTracking().Single(v => v.Sku == "BRAND-NEW");
        Assert.Equal(12, added.StockQuantity);
        var tx = Assert.Single(check.InventoryTransactions.AsNoTracking().Where(t => t.ProductVariantId == added.Id));
        Assert.Equal(12, tx.QuantityChange);
    }

    [Fact]
    public async Task DeleteProduct_WithOrders_IsRefusedAndKeepsHistory()
    {
        var productId = _db.SeedProduct(stock: 5);
        using (var ctx = _db.CreateContext())
            Assert.True((await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(productId))).Succeeded);

        using var ctx2 = _db.CreateContext();
        var result = await new ProductService(ctx2).DeleteProductAsync(productId);

        Assert.False(result.Succeeded);
        using var check = _db.CreateContext();
        Assert.True(check.Products.Any(p => p.Id == productId));
    }

    [Fact]
    public async Task DeleteProduct_WithStockHistoryOnly_IsRefusedAndKeepsAuditTrail()
    {
        var productId = _db.SeedProduct(stock: 5);
        using (var ctx = _db.CreateContext())
            Assert.True((await new InventoryService(ctx).AdjustStockAsync(new StockAdjustmentRequest
            {
                ProductId = productId, QuantityChange = 3, ReasonType = InventoryTransactionType.Restock, Reason = "Delivery"
            })).Succeeded);

        using var ctx2 = _db.CreateContext();
        var result = await new ProductService(ctx2).DeleteProductAsync(productId);

        Assert.False(result.Succeeded);
        using var check = _db.CreateContext();
        Assert.True(check.InventoryTransactions.Any(t => t.ProductId == productId));
    }

    [Fact]
    public async Task DeleteProduct_WithoutHistory_Succeeds()
    {
        var productId = _db.SeedProduct(stock: 0);

        using var ctx = _db.CreateContext();
        var result = await new ProductService(ctx).DeleteProductAsync(productId);

        Assert.True(result.Succeeded, result.Message);
    }
}
