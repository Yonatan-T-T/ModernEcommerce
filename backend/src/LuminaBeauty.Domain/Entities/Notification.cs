using LuminaBeauty.Domain.Common;

namespace LuminaBeauty.Domain.Entities;

public class Notification : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Type { get; set; } = "Info"; // "Info", "Success", "Warning", "Alert"
    public string Category { get; set; } = "General"; // "Product", "Stock", "Promo", "Order", "Verification", "Review"
    public string? LinkUrl { get; set; }

    public bool IsRead { get; set; } = false;
    public DateTime? ReadAt { get; set; }
}
