using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Products;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;
using System.Text.RegularExpressions;

namespace LuminaBeauty.Application.Services;

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetProductsAsync(ProductFilterParams filter);
    Task<Result<ProductDto>> GetProductByIdAsync(int id);
    Task<Result<ProductDto>> GetProductBySlugAsync(string slug);
    Task<List<ProductDto>> GetFeaturedProductsAsync();
    Task<List<ProductDto>> GetBestSellersAsync();
    Task<Result<ProductDto>> CreateProductAsync(CreateProductRequest request, string? createdByName = null, int? createdByUserId = null);
    Task<Result<ProductDto>> UpdateProductAsync(UpdateProductRequest request);
    Task<Result<bool>> DeleteProductAsync(int id);
    /// <summary>The SKU a new product in this category would get if the admin leaves the field to the system.</summary>
    Task<string> SuggestSkuAsync(int categoryId);
    Task<Result<bool>> ToggleProductActiveAsync(int id);
}

public class ProductService : IProductService
{
    private readonly IApplicationDbContext _context;
    private readonly INotificationService? _notificationService;

    public ProductService(IApplicationDbContext context, INotificationService? notificationService = null)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task<PagedResult<ProductDto>> GetProductsAsync(ProductFilterParams filter)
    {
        var query = _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(search) ||
                p.Description.ToLower().Contains(search) ||
                p.ShortDescription.ToLower().Contains(search) ||
                p.Sku.ToLower().Contains(search) ||
                p.Brand.Name.ToLower().Contains(search) ||
                p.Category.Name.ToLower().Contains(search));
        }

        if (filter.CategoryId.HasValue && filter.CategoryId.Value > 0)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (filter.BrandId.HasValue && filter.BrandId.Value > 0)
        {
            query = query.Where(p => p.BrandId == filter.BrandId.Value);
        }

        if (filter.SkinType.HasValue && filter.SkinType.Value != SkinType.All)
        {
            query = query.Where(p => p.SkinType == filter.SkinType.Value || p.SkinType == SkinType.All);
        }

        if (filter.MinPrice.HasValue)
        {
            query = query.Where(p => p.Price >= filter.MinPrice.Value);
        }

        if (filter.MaxPrice.HasValue)
        {
            query = query.Where(p => p.Price <= filter.MaxPrice.Value);
        }

        if (filter.MinRating.HasValue)
        {
            query = query.Where(p => p.Rating >= filter.MinRating.Value);
        }

        if (filter.InStockOnly == true)
        {
            query = query.Where(p => p.StockQuantity > 0 || p.Variants.Any(v => v.StockQuantity > 0));
        }

        if (filter.IsFeatured == true)
        {
            query = query.Where(p => p.IsFeatured);
        }

        if (filter.IsBestSeller == true)
        {
            query = query.Where(p => p.IsBestSeller);
        }

        // Sorting (cast decimal Price to double for SQLite ORDER BY compatibility)
        query = filter.SortBy switch
        {
            "price_asc" => query.OrderBy(p => (double)p.Price),
            "price_desc" => query.OrderByDescending(p => (double)p.Price),
            "rating" => query.OrderByDescending(p => p.Rating),
            "newest" => query.OrderByDescending(p => p.CreatedAt),
            "name_asc" => query.OrderBy(p => p.Name),
            _ => query.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
        };

        var (pageIndex, pageSize) = Paging.Normalize(filter.PageIndex, filter.PageSize);

        var totalCount = await query.CountAsync();
        var items = await query
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        await MarkSkuLocksAsync(dtos);
        return new PagedResult<ProductDto>(dtos, totalCount, pageIndex, pageSize);
    }

    public async Task<Result<ProductDto>> GetProductByIdAsync(int id)
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
            return Result<ProductDto>.Failure("Product not found.");

        var dto = MapToDto(product);
        dto.IsSkuLocked = await HasSalesOrStockHistoryAsync(id);
        return Result<ProductDto>.Success(dto);
    }

    public async Task<Result<ProductDto>> GetProductBySlugAsync(string slug)
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Slug.ToLower() == slug.ToLower());

        if (product == null)
            return Result<ProductDto>.Failure("Product not found.");

        return Result<ProductDto>.Success(MapToDto(product));
    }

    public async Task<List<ProductDto>> GetFeaturedProductsAsync()
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Where(p => p.IsActive && p.IsFeatured)
            .Take(8)
            .ToListAsync();

        return products.Select(MapToDto).ToList();
    }

    public async Task<List<ProductDto>> GetBestSellersAsync()
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Where(p => p.IsActive && p.IsBestSeller)
            .Take(8)
            .ToListAsync();

        return products.Select(MapToDto).ToList();
    }

    public async Task<Result<ProductDto>> CreateProductAsync(CreateProductRequest request, string? createdByName = null, int? createdByUserId = null)
    {
        // A blank SKU means "generate one for me" (LB-{CATEGORY}-{NNN}).
        var normalizedSku = (request.Sku ?? string.Empty).Trim().ToUpperInvariant();
        var skuIsGenerated = normalizedSku.Length == 0;
        if (skuIsGenerated)
        {
            normalizedSku = await SkuGenerator.NextProductSkuAsync(_context, request.CategoryId);
        }
        else if (await _context.Products.AnyAsync(p => p.Sku == normalizedSku))
        {
            return Result<ProductDto>.Failure($"A product with SKU '{normalizedSku}' already exists. Please use a unique SKU.");
        }

        var slug = GenerateSlug(request.Name);
        if (await _context.Products.AnyAsync(p => p.Slug == slug))
        {
            slug = $"{slug}-{DateTime.UtcNow.Ticks % 10000}";
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            Slug = slug,
            ShortDescription = request.ShortDescription,
            Description = request.Description,
            Sku = normalizedSku,
            Price = request.Price,
            CostPrice = request.CostPrice,
            CompareAtPrice = request.CompareAtPrice,
            WeightGrams = request.WeightGrams > 0 ? request.WeightGrams : 150m,
            CategoryId = request.CategoryId,
            BrandId = request.BrandId,
            SkinType = request.SkinType,
            Ingredients = request.Ingredients,
            HowToUse = request.HowToUse,
            StockQuantity = request.StockQuantity,
            LowStockThreshold = request.LowStockThreshold,
            IsActive = request.IsActive,
            IsFeatured = request.IsFeatured,
            IsBestSeller = request.IsBestSeller,
            CreatedAt = DateTime.UtcNow
        };

        if (request.ImageUrls != null && request.ImageUrls.Count > 0)
        {
            for (int i = 0; i < request.ImageUrls.Count; i++)
            {
                product.Images.Add(new ProductImage
                {
                    ImageUrl = request.ImageUrls[i],
                    IsPrimary = i == 0,
                    DisplayOrder = i,
                    AltText = request.Name
                });
            }
        }

        if (request.Variants != null && request.Variants.Count > 0)
        {
            foreach (var v in request.Variants)
            {
                product.Variants.Add(new ProductVariant
                {
                    Sku = (v.Sku ?? string.Empty).Trim().ToUpperInvariant(),
                    VariantName = v.VariantName.Trim(),
                    Size = v.Size,
                    Shade = v.Shade,
                    ShadeColorHex = v.ShadeColorHex,
                    Price = v.Price > 0 ? v.Price : request.Price,
                    CostPrice = v.CostPrice > 0 ? v.CostPrice : request.CostPrice,
                    WeightGrams = v.WeightGrams,
                    StockQuantity = v.StockQuantity,
                    IsActive = v.IsActive
                });
            }
        }

        var generatedVariants = product.Variants.Where(v => string.IsNullOrWhiteSpace(v.Sku)).ToList();
        SkuGenerator.FillMissingVariantSkus(product);

        _context.Products.Add(product);
        await SaveNewProductAsync(product, skuIsGenerated, generatedVariants);

        var submittedBy = string.IsNullOrWhiteSpace(createdByName) ? "Admin" : createdByName;
        var now = DateTime.UtcNow;

        if (product.Variants.Count > 0)
        {
            foreach (var v in product.Variants)
            {
                _context.StockVerifications.Add(new StockVerification
                {
                    VerificationType = "NewProduct",
                    ProductId = product.Id,
                    ProductVariantId = v.Id,
                    ProductName = product.Name,
                    VariantName = v.VariantName,
                    Sku = v.Sku,
                    SellingPrice = v.Price,
                    QuantitySubmitted = v.StockQuantity,
                    PreviousStock = 0,
                    NewStock = v.StockQuantity,
                    AdminNotes = "New product added by Admin",
                    SubmittedByUserId = createdByUserId,
                    SubmittedByName = submittedBy,
                    SubmittedAt = now,
                    Status = StockVerificationStatus.Pending,
                    CreatedAt = now
                });
            }
        }
        else
        {
            _context.StockVerifications.Add(new StockVerification
            {
                VerificationType = "NewProduct",
                ProductId = product.Id,
                ProductVariantId = null,
                ProductName = product.Name,
                VariantName = null,
                Sku = product.Sku,
                SellingPrice = product.Price,
                QuantitySubmitted = product.StockQuantity,
                PreviousStock = 0,
                NewStock = product.StockQuantity,
                AdminNotes = "New product added by Admin",
                SubmittedByUserId = createdByUserId,
                SubmittedByName = submittedBy,
                SubmittedAt = now,
                Status = StockVerificationStatus.Pending,
                CreatedAt = now
            });
        }

        await _context.SaveChangesAsync();

        if (_notificationService != null)
        {
            if (product.IsActive)
            {
                await _notificationService.NotifyRoleAsync(
                    "Customer",
                    $"New Arrival: {product.Name}",
                    $"Explore our newest addition '{product.Name}' now available in the store.",
                    "Info",
                    "Product",
                    $"/product/{product.Slug}");
            }

            var totalAddedQty = product.Variants.Count > 0
                ? product.Variants.Sum(v => v.StockQuantity)
                : product.StockQuantity;

            await _notificationService.NotifyRoleAsync(
                "Sales",
                $"Verify New Product: {product.Name}",
                $"Admin added '{product.Name}' ({totalAddedQty} units). Please inspect and accept or deny.",
                "Info",
                "Verification",
                "/sales/verifications");
        }

        return await GetProductByIdAsync(product.Id);
    }

    public async Task<Result<ProductDto>> UpdateProductAsync(UpdateProductRequest request)
    {
        var product = await _context.Products
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == request.Id);

        if (product == null)
            return Result<ProductDto>.Failure("Product not found.");

        // A blank SKU on edit keeps the current one.
        var normalizedSku = (request.Sku ?? string.Empty).Trim().ToUpperInvariant();
        if (normalizedSku.Length == 0)
            normalizedSku = product.Sku;

        var previousSku = product.Sku;
        // Only a real change counts; a case-only difference (older lowercase data) keeps the stored value.
        var skuChanged = !string.Equals(normalizedSku, previousSku, StringComparison.OrdinalIgnoreCase);
        if (!skuChanged)
            normalizedSku = previousSku;
        if (skuChanged)
        {
            // Orders and stock records refer to the product by this SKU; changing it would break that link.
            if (await HasSalesOrStockHistoryAsync(product.Id))
                return Result<ProductDto>.Failure(
                    $"The SKU can't be changed because this product already has sales or stock history. It stays '{previousSku}'.");

            if (await _context.Products.AnyAsync(p => p.Sku == normalizedSku && p.Id != request.Id))
                return Result<ProductDto>.Failure($"Another product with SKU '{normalizedSku}' already exists. Please use a unique SKU.");
        }

        product.Name = request.Name.Trim();
        product.ShortDescription = request.ShortDescription;
        product.Description = request.Description;
        product.Sku = normalizedSku;
        product.Price = request.Price;
        product.CostPrice = request.CostPrice;
        product.CompareAtPrice = request.CompareAtPrice;
        product.WeightGrams = request.WeightGrams > 0 ? request.WeightGrams : product.WeightGrams;
        product.CategoryId = request.CategoryId;
        product.BrandId = request.BrandId;
        product.SkinType = request.SkinType;
        product.Ingredients = request.Ingredients;
        product.HowToUse = request.HowToUse;
        // StockQuantity is intentionally not taken from the form: the form's value is stale as soon as
        // anything sells. Stock changes go through InventoryService.AdjustStockAsync (atomic + audited).
        product.LowStockThreshold = request.LowStockThreshold;
        product.IsActive = request.IsActive;
        product.IsFeatured = request.IsFeatured;
        product.IsBestSeller = request.IsBestSeller;
        product.UpdatedAt = DateTime.UtcNow;

        if (request.ImageUrls != null && request.ImageUrls.Count > 0)
        {
            _context.ProductImages.RemoveRange(product.Images);
            for (int i = 0; i < request.ImageUrls.Count; i++)
            {
                product.Images.Add(new ProductImage
                {
                    ImageUrl = request.ImageUrls[i],
                    IsPrimary = i == 0,
                    DisplayOrder = i,
                    AltText = request.Name
                });
            }
        }

        var newVariants = new List<ProductVariant>();
        if (request.Variants != null)
        {
            var unmatched = product.Variants.ToList();
            foreach (var v in request.Variants)
            {
                var sku = (v.Sku ?? string.Empty).Trim().ToUpperInvariant();
                // Match by id when the client sends it, otherwise by SKU, so variant ids (and the order,
                // stock and cart history that reference them) survive an edit.
                var existing = v.Id.HasValue && v.Id.Value > 0
                    ? unmatched.FirstOrDefault(x => x.Id == v.Id.Value)
                    : sku.Length > 0
                        ? unmatched.FirstOrDefault(x => string.Equals(x.Sku, sku, StringComparison.OrdinalIgnoreCase))
                        : null;

                var target = existing ?? new ProductVariant { StockQuantity = Math.Max(0, v.StockQuantity) };
                // Blank keeps the variant's current SKU; still-blank ones are generated below.
                if (sku.Length > 0 || existing == null)
                    target.Sku = sku;
                target.VariantName = v.VariantName.Trim();
                target.Size = v.Size;
                target.Shade = v.Shade;
                target.ShadeColorHex = v.ShadeColorHex;
                target.Price = v.Price > 0 ? v.Price : request.Price;
                target.CostPrice = v.CostPrice > 0 ? v.CostPrice : request.CostPrice;
                target.WeightGrams = v.WeightGrams;
                target.IsActive = v.IsActive;

                if (existing != null)
                {
                    unmatched.Remove(existing); // stock of an existing variant is never taken from the form
                }
                else
                {
                    product.Variants.Add(target);
                    newVariants.Add(target);
                }
            }

            // Variants dropped from the form: keep (deactivated) anything with history, delete the rest.
            foreach (var removed in unmatched)
            {
                var hasHistory =
                    await _context.OrderItems.AnyAsync(i => i.ProductVariantId == removed.Id) ||
                    await _context.InventoryTransactions.AnyAsync(t => t.ProductVariantId == removed.Id) ||
                    await _context.StockVerifications.AnyAsync(s => s.ProductVariantId == removed.Id);
                if (hasHistory)
                {
                    removed.IsActive = false;
                }
                else
                {
                    _context.CartItems.RemoveRange(_context.CartItems.Where(c => c.ProductVariantId == removed.Id));
                    _context.ProductVariants.Remove(removed);
                }
            }
        }

        var remainingVariants = product.Variants
            .Where(v => _context.Entry(v).State != EntityState.Deleted)
            .ToList();

        // Variant SKUs built from the old product SKU follow the new one (only possible before any history).
        if (skuChanged)
        {
            foreach (var v in remainingVariants.Where(v => v.Sku.StartsWith(previousSku + "-", StringComparison.OrdinalIgnoreCase)))
                v.Sku = normalizedSku + v.Sku[previousSku.Length..];
        }

        SkuGenerator.FillMissingVariantSkus(product);

        await _context.SaveChangesAsync();

        // Initial stock of variants added during an edit enters the audit trail.
        foreach (var added in newVariants.Where(v => v.StockQuantity > 0))
        {
            _context.InventoryTransactions.Add(new InventoryTransaction
            {
                ProductId = product.Id,
                ProductVariantId = added.Id,
                TransactionType = InventoryTransactionType.Restock,
                QuantityChange = added.StockQuantity,
                QuantityAfter = added.StockQuantity,
                Reason = $"Initial stock for new variant '{added.VariantName}'",
                PerformedByName = "Admin",
                CreatedAt = DateTime.UtcNow
            });
        }
        if (newVariants.Count > 0)
        {
            await _context.SaveChangesAsync();
        }

        return await GetProductByIdAsync(product.Id);
    }

    public Task<string> SuggestSkuAsync(int categoryId) =>
        SkuGenerator.NextProductSkuAsync(_context, categoryId);

    /// <summary>
    /// Saves a newly added product. When its SKU was generated and another admin took the same number at
    /// the same moment (unique index violation), it moves to the next free number and tries again.
    /// </summary>
    private async Task SaveNewProductAsync(Product product, bool skuIsGenerated, List<ProductVariant> generatedVariants)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException) when (skuIsGenerated && attempt < 3)
            {
                var oldSku = product.Sku;
                product.Sku = await SkuGenerator.NextProductSkuAsync(_context, product.CategoryId);
                foreach (var v in generatedVariants)
                    v.Sku = product.Sku + v.Sku[oldSku.Length..];
            }
        }
    }

    /// <summary>Sales or stock movements reference the product; its SKU is then fixed and it can't be deleted.</summary>
    private async Task<bool> HasSalesOrStockHistoryAsync(int productId) =>
        await _context.OrderItems.AnyAsync(i => i.ProductId == productId) ||
        await _context.InventoryTransactions.AnyAsync(t => t.ProductId == productId);

    private async Task MarkSkuLocksAsync(IReadOnlyCollection<ProductDto> products)
    {
        if (products.Count == 0) return;
        var ids = products.Select(p => p.Id).ToList();
        var locked = (await _context.OrderItems.Where(i => ids.Contains(i.ProductId)).Select(i => i.ProductId).Distinct().ToListAsync())
            .Concat(await _context.InventoryTransactions.Where(t => ids.Contains(t.ProductId)).Select(t => t.ProductId).Distinct().ToListAsync())
            .ToHashSet();
        foreach (var p in products)
            p.IsSkuLocked = locked.Contains(p.Id);
    }

    public async Task<Result<bool>> DeleteProductAsync(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
            return Result<bool>.Failure("Product not found.");

        // Deleting would erase (cascade) the stock audit trail, or fail on order history.
        if (await HasSalesOrStockHistoryAsync(id))
        {
            return Result<bool>.Failure(
                "This product has sales or stock history and can't be deleted. Deactivate it instead to hide it from the store.");
        }

        _context.Products.Remove(product);
        await _context.SaveChangesAsync();
        return Result<bool>.Success(true, "Product deleted successfully");
    }

    public async Task<Result<bool>> ToggleProductActiveAsync(int id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product == null)
            return Result<bool>.Failure("Product not found.");

        product.IsActive = !product.IsActive;
        product.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return Result<bool>.Success(product.IsActive, $"Product is now {(product.IsActive ? "Active" : "Inactive")}");
    }

    private static ProductDto MapToDto(Product p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Slug = p.Slug,
        ShortDescription = p.ShortDescription,
        Description = p.Description,
        Sku = p.Sku,
        Price = p.Price,
        CostPrice = p.CostPrice,
        CompareAtPrice = p.CompareAtPrice,
        WeightGrams = p.WeightGrams,
        CategoryId = p.CategoryId,
        CategoryName = p.Category?.Name ?? string.Empty,
        BrandId = p.BrandId,
        BrandName = p.Brand?.Name ?? string.Empty,
        SkinType = p.SkinType,
        Ingredients = p.Ingredients,
        HowToUse = p.HowToUse,
        StockQuantity = p.StockQuantity,
        LowStockThreshold = p.LowStockThreshold,
        IsActive = p.IsActive,
        IsFeatured = p.IsFeatured,
        IsBestSeller = p.IsBestSeller,
        Rating = p.Rating,
        ReviewCount = p.ReviewCount,
        PrimaryImageUrl = p.Images.FirstOrDefault(i => i.IsPrimary)?.ImageUrl ?? p.Images.FirstOrDefault()?.ImageUrl,
        Images = p.Images.Select(i => new ProductImageDto
        {
            Id = i.Id,
            ImageUrl = i.ImageUrl,
            AltText = i.AltText,
            IsPrimary = i.IsPrimary,
            DisplayOrder = i.DisplayOrder
        }).ToList(),
        Variants = p.Variants.Select(v => new ProductVariantDto
        {
            Id = v.Id,
            ProductId = v.ProductId,
            Sku = v.Sku,
            VariantName = v.VariantName,
            Size = v.Size,
            Shade = v.Shade,
            ShadeColorHex = v.ShadeColorHex,
            Price = v.Price,
            CostPrice = v.CostPrice,
            WeightGrams = v.WeightGrams,
            StockQuantity = v.StockQuantity,
            IsActive = v.IsActive
        }).ToList()
    };

    private static string GenerateSlug(string phrase)
    {
        string str = phrase.ToLowerInvariant();
        str = Regex.Replace(str, @"[^a-z0-9\s-]", "");
        str = Regex.Replace(str, @"\s+", " ").Trim();
        str = Regex.Replace(str, @"\s", "-");
        return str;
    }
}
