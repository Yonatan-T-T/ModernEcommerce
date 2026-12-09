using LuminaBeauty.Application.DTOs.Orders;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;
using LuminaBeauty.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

/// <summary>
/// A throwaway SQLite database file per test. A real file (not :memory:) is used so that
/// several DbContexts can hold independent connections, which is what happens across
/// concurrent HTTP requests in production.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly string _path;
    private readonly string _connectionString;

    public TestDatabase()
    {
        _path = Path.Combine(Path.GetTempPath(), $"lumina-test-{Guid.NewGuid():N}.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _path,
            Pooling = false,
            DefaultTimeout = 30
        }.ToString();

        using var ctx = CreateContext();
        ctx.Database.EnsureCreated();
    }

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    /// <summary>Seeds a category, brand and one simple product. Returns the product id.</summary>
    public int SeedProduct(int stock, decimal price = 100m, decimal cost = 40m, bool isActive = true)
    {
        using var ctx = CreateContext();
        var (categoryId, brandId) = EnsureCategoryAndBrand(ctx);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var product = new Product
        {
            Name = $"Test Serum {suffix}",
            Slug = $"test-serum-{suffix}",
            Sku = $"SKU-{suffix}",
            Price = price,
            CostPrice = cost,
            CategoryId = categoryId,
            BrandId = brandId,
            StockQuantity = stock,
            IsActive = isActive
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    /// <summary>Seeds a product with the given variants. Returns (productId, variantIds in order).</summary>
    public (int ProductId, int[] VariantIds) SeedProductWithVariants(params (int Stock, bool IsActive)[] variants)
    {
        using var ctx = CreateContext();
        var (categoryId, brandId) = EnsureCategoryAndBrand(ctx);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var product = new Product
        {
            Name = $"Test Lipstick {suffix}",
            Slug = $"test-lipstick-{suffix}",
            Sku = $"SKU-{suffix}",
            Price = 50m,
            CostPrice = 20m,
            CategoryId = categoryId,
            BrandId = brandId,
            StockQuantity = 0,
            IsActive = true
        };
        for (var i = 0; i < variants.Length; i++)
        {
            product.Variants.Add(new ProductVariant
            {
                Sku = $"SKU-{suffix}-{i}",
                VariantName = $"Shade {i}",
                Price = 55m,
                CostPrice = 22m,
                StockQuantity = variants[i].Stock,
                IsActive = variants[i].IsActive
            });
        }
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return (product.Id, product.Variants.Select(v => v.Id).ToArray());
    }

    public int SeedCoupon(string code, int? usageLimit = null, decimal percent = 10m)
    {
        using var ctx = CreateContext();
        var coupon = new Coupon
        {
            Code = code,
            DiscountType = DiscountType.Percentage,
            DiscountValue = percent,
            UsageLimit = usageLimit,
            IsActive = true
        };
        ctx.Coupons.Add(coupon);
        ctx.SaveChanges();
        return coupon.Id;
    }

    public int SeedUser(string email, string role = "Customer")
    {
        using var ctx = CreateContext();
        var user = new User { FullName = "Test User", Email = email, PasswordHash = "x", Role = role };
        ctx.Users.Add(user);
        ctx.SaveChanges();
        return user.Id;
    }

    public int ProductStock(int productId)
    {
        using var ctx = CreateContext();
        return ctx.Products.AsNoTracking().Single(p => p.Id == productId).StockQuantity;
    }

    public int VariantStock(int variantId)
    {
        using var ctx = CreateContext();
        return ctx.ProductVariants.AsNoTracking().Single(v => v.Id == variantId).StockQuantity;
    }

    public int OrderCount()
    {
        using var ctx = CreateContext();
        return ctx.Orders.Count();
    }

    public static CreateOrderRequest OrderFor(int productId, int quantity = 1, int? variantId = null, string email = "buyer@example.com",
        string? couponCode = null, string? clientRequestId = null) => new()
    {
        CustomerName = "Test Buyer",
        CustomerEmail = email,
        CustomerPhone = "0911000000",
        PaymentMethod = "CreditCard",
        ShippingAddress = new CheckoutAddressDto
        {
            FullName = "Test Buyer",
            StreetAddress = "1 Test St",
            City = "Addis Ababa",
            State = "AA",
            PostalCode = "1000",
            Country = "Ethiopia"
        },
        CouponCode = couponCode,
        ClientRequestId = clientRequestId,
        Items = new List<CreateOrderItemDto>
        {
            new() { ProductId = productId, ProductVariantId = variantId, Quantity = quantity }
        }
    };

    private static (int CategoryId, int BrandId) EnsureCategoryAndBrand(ApplicationDbContext ctx)
    {
        var category = ctx.Categories.FirstOrDefault();
        if (category == null)
        {
            category = new Category { Name = "Skincare", Slug = "skincare" };
            ctx.Categories.Add(category);
        }
        var brand = ctx.Brands.FirstOrDefault();
        if (brand == null)
        {
            brand = new Brand { Name = "Test Atelier", Slug = "test-atelier" };
            ctx.Brands.Add(brand);
        }
        ctx.SaveChanges();
        return (category.Id, brand.Id);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { File.Delete(_path); } catch (IOException) { /* best effort */ }
    }
}
