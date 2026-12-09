using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common.Interfaces;

namespace LuminaBeauty.Application.Services;

/// <summary>
/// Atomic stock mutations. Every change is a single conditional UPDATE executed in the
/// database (<c>SET StockQuantity = StockQuantity + delta WHERE StockQuantity + delta &gt;= 0</c>),
/// so concurrent requests can never oversell or overwrite each other's changes, regardless
/// of what values the caller's DbContext happens to have loaded.
///
/// Callers must NOT also assign <c>StockQuantity</c> on tracked entities, or SaveChanges
/// would write the stale in-memory value back over the atomic update.
/// </summary>
internal static class StockOperations
{
    /// <summary>
    /// Applies <paramref name="delta"/> to the variant (if given) or the product.
    /// Returns the new stock level, or <c>null</c> if the row does not exist or the
    /// change would take stock below zero (nothing is modified in that case).
    /// </summary>
    public static async Task<int?> TryApplyDeltaAsync(IApplicationDbContext context, int productId, int? variantId, int delta)
    {
        if (variantId.HasValue)
        {
            var id = variantId.Value;
            var rows = await context.ProductVariants
                .Where(v => v.Id == id && v.ProductId == productId && v.StockQuantity + delta >= 0)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity + delta));
            if (rows == 0) return null;

            return await context.ProductVariants
                .Where(v => v.Id == id)
                .Select(v => v.StockQuantity)
                .SingleAsync();
        }

        var productRows = await context.Products
            .Where(p => p.Id == productId && p.StockQuantity + delta >= 0)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.StockQuantity, p => p.StockQuantity + delta));
        if (productRows == 0) return null;

        return await context.Products
            .Where(p => p.Id == productId)
            .Select(p => p.StockQuantity)
            .SingleAsync();
    }

    /// <summary>Reads the current stock straight from the database (bypasses tracked entities).</summary>
    public static async Task<int> GetCurrentStockAsync(IApplicationDbContext context, int productId, int? variantId)
    {
        if (variantId.HasValue)
        {
            var id = variantId.Value;
            return await context.ProductVariants.Where(v => v.Id == id).Select(v => v.StockQuantity).FirstOrDefaultAsync();
        }
        return await context.Products.Where(p => p.Id == productId).Select(p => p.StockQuantity).FirstOrDefaultAsync();
    }

    /// <summary>Total sellable stock for a product: sum of variants if it has any, otherwise the product's own stock.</summary>
    public static async Task<int> GetTotalStockAsync(IApplicationDbContext context, int productId)
    {
        var variantStocks = await context.ProductVariants
            .Where(v => v.ProductId == productId)
            .Select(v => v.StockQuantity)
            .ToListAsync();
        if (variantStocks.Count > 0) return variantStocks.Sum();

        return await context.Products.Where(p => p.Id == productId).Select(p => p.StockQuantity).FirstOrDefaultAsync();
    }
}
