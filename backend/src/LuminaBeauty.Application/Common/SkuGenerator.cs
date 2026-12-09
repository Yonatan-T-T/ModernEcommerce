using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Domain.Entities;

namespace LuminaBeauty.Application.Common;

/// <summary>
/// Builds SKUs in the store's pattern:
/// product <c>LB-{CATEGORY}-{NNN}</c> (e.g. LB-SKIN-007), variant <c>{product SKU}-{size or shade}</c> (e.g. LB-SKIN-007-50ML).
/// The number is one store-wide sequence, so it stays unique even if the product later moves category.
/// </summary>
public static class SkuGenerator
{
    public const string Prefix = "LB";
    private const int CategoryCodeLength = 4;
    private const int VariantSuffixMaxLength = 12;

    private static readonly Regex SequencePattern = new($"^{Prefix}-[A-Z0-9]+-(\\d+)$", RegexOptions.Compiled);

    /// <summary>"Skincare" → SKIN, "Body &amp; Hair" → BODY. Falls back to GEN when the name has no letters or digits.</summary>
    public static string CategoryCode(string? categoryName)
    {
        var code = Clean(categoryName);
        return code.Length == 0 ? "GEN" : code[..Math.Min(CategoryCodeLength, code.Length)];
    }

    /// <summary>The SKU the next new product in this category would get.</summary>
    public static async Task<string> NextProductSkuAsync(
        IApplicationDbContext context, int categoryId, CancellationToken cancellationToken = default)
    {
        var categoryName = await context.Categories
            .Where(c => c.Id == categoryId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken);

        // Only SKUs in our own pattern count towards the sequence; imported/custom codes are ignored.
        var existing = await context.Products
            .Where(p => p.Sku.StartsWith(Prefix + "-"))
            .Select(p => p.Sku)
            .ToListAsync(cancellationToken);

        var highest = existing
            .Select(s => SequencePattern.Match(s))
            .Where(m => m.Success && int.TryParse(m.Groups[1].Value, out _))
            .Select(m => int.Parse(m.Groups[1].Value))
            .DefaultIfEmpty(0)
            .Max();

        return $"{Prefix}-{CategoryCode(categoryName)}-{highest + 1:D3}";
    }

    /// <summary>
    /// Gives every variant of <paramref name="product"/> that has no SKU one derived from the product SKU,
    /// unique within the product. Variants that already have a SKU are left alone.
    /// </summary>
    public static void FillMissingVariantSkus(Product product)
    {
        var taken = new HashSet<string>(
            product.Variants.Where(v => !string.IsNullOrWhiteSpace(v.Sku)).Select(v => v.Sku),
            StringComparer.OrdinalIgnoreCase);

        var index = 0;
        foreach (var variant in product.Variants)
        {
            index++;
            if (!string.IsNullOrWhiteSpace(variant.Sku))
                continue;

            var suffix = Clean(variant.Size);
            if (suffix.Length == 0) suffix = Clean(variant.Shade);
            if (suffix.Length == 0) suffix = Clean(variant.VariantName);
            if (suffix.Length == 0) suffix = $"V{index}";
            if (suffix.Length > VariantSuffixMaxLength) suffix = suffix[..VariantSuffixMaxLength];

            var candidate = $"{product.Sku}-{suffix}";
            var n = 2;
            while (taken.Contains(candidate))
                candidate = $"{product.Sku}-{suffix}-{n++}";

            variant.Sku = candidate;
            taken.Add(candidate);
        }
    }

    /// <summary>Uppercase letters and digits only: "50 ml" → 50ML, "01 Alabaster" → 01ALABASTER.</summary>
    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (var ch in value.Normalize(NormalizationForm.FormD))
        {
            if (ch < 128 && char.IsLetterOrDigit(ch))
                sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }
}
