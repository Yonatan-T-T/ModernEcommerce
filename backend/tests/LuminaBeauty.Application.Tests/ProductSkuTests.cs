using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.DTOs.Products;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Infrastructure.Persistence;
using LuminaBeauty.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

/// <summary>SKU generation, variant SKUs, and the SKU lock once a product has history.</summary>
public class ProductSkuTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private int CategoryId(string name = "Skincare")
    {
        using var ctx = _db.CreateContext();
        var existing = ctx.Categories.FirstOrDefault(c => c.Name == name);
        if (existing != null) return existing.Id;
        var category = new Category { Name = name, Slug = name.ToLowerInvariant().Replace(" ", "-") };
        ctx.Categories.Add(category);
        ctx.SaveChanges();
        return category.Id;
    }

    private int BrandId()
    {
        using var ctx = _db.CreateContext();
        var brand = ctx.Brands.FirstOrDefault();
        if (brand != null) return brand.Id;
        brand = new Brand { Name = "Test Atelier", Slug = "test-atelier" };
        ctx.Brands.Add(brand);
        ctx.SaveChanges();
        return brand.Id;
    }

    private CreateProductRequest NewProduct(string sku = "", string categoryName = "Skincare", params CreateVariantRequest[] variants) => new()
    {
        Name = $"Serum {Guid.NewGuid():N}",
        Sku = sku,
        Price = 100m,
        CostPrice = 40m,
        CategoryId = CategoryId(categoryName),
        BrandId = BrandId(),
        StockQuantity = 5,
        Variants = variants.ToList()
    };

    private async Task<ProductDto> CreateAsync(CreateProductRequest request)
    {
        using var ctx = _db.CreateContext();
        var result = await new ProductService(ctx).CreateProductAsync(request);
        Assert.True(result.Succeeded, result.Message);
        return result.Data!;
    }

    [Theory]
    [InlineData("Skincare", "SKIN")]
    [InlineData("Body & Hair", "BODY")]
    [InlineData("Lip", "LIP")]
    [InlineData("  ", "GEN")]
    public void CategoryCode_UsesFirstFourLettersOrDigits(string name, string expected) =>
        Assert.Equal(expected, SkuGenerator.CategoryCode(name));

    [Fact]
    public async Task Create_WithBlankSku_GeneratesNextNumberInStoreSequence()
    {
        await CreateAsync(NewProduct(sku: "LB-MAKE-004"));
        await CreateAsync(NewProduct(sku: "SUPPLIER-9999")); // custom codes don't affect the sequence

        var created = await CreateAsync(NewProduct(sku: "  "));

        Assert.Equal("LB-SKIN-005", created.Sku);
    }

    [Fact]
    public async Task Create_WithTypedSku_KeepsIt_AndRejectsDuplicates()
    {
        var created = await CreateAsync(NewProduct(sku: "abc-1"));
        Assert.Equal("ABC-1", created.Sku);

        using var ctx = _db.CreateContext();
        var duplicate = await new ProductService(ctx).CreateProductAsync(NewProduct(sku: "ABC-1"));
        Assert.False(duplicate.Succeeded);
    }

    [Fact]
    public async Task Create_GeneratesVariantSkusFromProductSku()
    {
        var created = await CreateAsync(NewProduct("", "Skincare",
            new CreateVariantRequest { VariantName = "Default Size (50ml)", Size = "50ml", StockQuantity = 3 },
            new CreateVariantRequest { VariantName = "Rose", Shade = "01 Rose", StockQuantity = 3 },
            new CreateVariantRequest { VariantName = "Big", Size = "50 ml", StockQuantity = 3 },
            new CreateVariantRequest { Sku = "custom-v", VariantName = "Custom", StockQuantity = 3 }));

        var skus = created.Variants.OrderBy(v => v.Id).Select(v => v.Sku).ToArray();
        Assert.Equal(new[] { "LB-SKIN-001-50ML", "LB-SKIN-001-01ROSE", "LB-SKIN-001-50ML-2", "CUSTOM-V" }, skus);

        using var ctx = _db.CreateContext();
        Assert.All(ctx.StockVerifications.AsNoTracking().ToList(), s => Assert.False(string.IsNullOrWhiteSpace(s.Sku)));
    }

    [Fact]
    public async Task SuggestSku_MatchesWhatCreateWillUse()
    {
        await CreateAsync(NewProduct(sku: "LB-SKIN-007"));

        using var ctx = _db.CreateContext();
        var suggestion = await new ProductService(ctx).SuggestSkuAsync(CategoryId("Fragrance"));

        Assert.Equal("LB-FRAG-008", suggestion);
    }

    private static UpdateProductRequest FormFor(ProductDto p) => new()
    {
        Id = p.Id, Name = p.Name, Sku = p.Sku, Price = p.Price, CostPrice = p.CostPrice,
        CategoryId = p.CategoryId, BrandId = p.BrandId, LowStockThreshold = p.LowStockThreshold, IsActive = p.IsActive,
        Variants = p.Variants.Select(v => new CreateVariantRequest
        {
            Id = v.Id, Sku = v.Sku, VariantName = v.VariantName, Size = v.Size, Price = v.Price,
            CostPrice = v.CostPrice, StockQuantity = v.StockQuantity, IsActive = v.IsActive
        }).ToList()
    };

    [Fact]
    public async Task Update_SkuChangeWithoutHistory_IsAllowed_AndVariantSkusFollow()
    {
        var created = await CreateAsync(NewProduct("", "Skincare",
            new CreateVariantRequest { VariantName = "50ml", Size = "50ml", StockQuantity = 0 }));
        Assert.False(created.IsSkuLocked);

        var form = FormFor(created);
        form.Sku = "LB-SKIN-900";
        using var ctx = _db.CreateContext();
        var result = await new ProductService(ctx).UpdateProductAsync(form);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("LB-SKIN-900", result.Data!.Sku);
        Assert.Equal("LB-SKIN-900-50ML", result.Data.Variants.Single().Sku);
    }

    [Fact]
    public async Task Update_SkuChangeAfterSale_IsRefused()
    {
        var created = await CreateAsync(NewProduct(sku: "LB-SKIN-001"));
        using (var ctx = _db.CreateContext())
            Assert.True((await new OrderService(ctx).CreateOrderAsync(TestDatabase.OrderFor(created.Id))).Succeeded);

        ProductDto reloaded;
        using (var ctx = _db.CreateContext())
            reloaded = (await new ProductService(ctx).GetProductByIdAsync(created.Id)).Data!;
        Assert.True(reloaded.IsSkuLocked);

        var form = FormFor(reloaded);
        form.Sku = "LB-SKIN-999";
        using (var ctx = _db.CreateContext())
            Assert.False((await new ProductService(ctx).UpdateProductAsync(form)).Succeeded);

        // Saving other changes with the same SKU still works.
        form.Sku = reloaded.Sku;
        form.Name = "Renamed";
        using (var ctx = _db.CreateContext())
            Assert.True((await new ProductService(ctx).UpdateProductAsync(form)).Succeeded);
    }

    [Fact]
    public async Task Update_BlankVariantSku_KeepsExistingOrGenerates()
    {
        var created = await CreateAsync(NewProduct("LB-SKIN-010", "Skincare",
            new CreateVariantRequest { VariantName = "30ml", Size = "30ml", StockQuantity = 0 }));
        var form = FormFor(created);
        form.Sku = "";
        form.Variants[0].Sku = "";
        form.Variants.Add(new CreateVariantRequest { VariantName = "100ml", Size = "100ml", StockQuantity = 0 });

        using var ctx = _db.CreateContext();
        var result = await new ProductService(ctx).UpdateProductAsync(form);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("LB-SKIN-010", result.Data!.Sku);
        Assert.Equal(new[] { "LB-SKIN-010-30ML", "LB-SKIN-010-100ML" },
            result.Data.Variants.OrderBy(v => v.Id).Select(v => v.Sku).ToArray());
    }

    [Fact]
    public async Task Seed_BackfillsBlankVariantSkus_OnExistingData()
    {
        var (productId, variantIds) = _db.SeedProductWithVariants((2, true));
        using (var ctx = _db.CreateContext())
        {
            ctx.ProductVariants.Where(v => v.Id == variantIds[0]).ExecuteUpdate(s => s.SetProperty(v => v.Sku, ""));
            ctx.Users.Add(new User { FullName = "Admin", Email = "admin@test.local", PasswordHash = "x", Role = "Admin" });
            ctx.SaveChanges();
        }

        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: new DbSeedOptions { SeedDemoData = false });

        using var check = _db.CreateContext();
        var productSku = check.Products.AsNoTracking().Single(p => p.Id == productId).Sku;
        Assert.Equal($"{productSku}-SHADE0", check.ProductVariants.AsNoTracking().Single(v => v.Id == variantIds[0]).Sku);
    }
}
