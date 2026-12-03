using LuminaBeauty.Domain.Common;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.Domain.Entities;

public class StockVerification : BaseEntity
{
    public string VerificationType { get; set; } = "Restock"; // "NewProduct" or "Restock"
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductVariantId { get; set; }
    public ProductVariant? ProductVariant { get; set; }

    public string ProductName { get; set; } = string.Empty;
    public string? VariantName { get; set; }
    public string Sku { get; set; } = string.Empty;
    public decimal SellingPrice { get; set; }

    public int QuantitySubmitted { get; set; }
    public int PreviousStock { get; set; }
    public int NewStock { get; set; }
    public string? AdminNotes { get; set; }

    public int? SubmittedByUserId { get; set; }
    public string SubmittedByName { get; set; } = "Admin";
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;

    public StockVerificationStatus Status { get; set; } = StockVerificationStatus.Pending;
    public int? ReviewedByUserId { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewComment { get; set; }
}
