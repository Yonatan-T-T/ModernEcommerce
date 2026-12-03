using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Domain.Entities;

namespace LuminaBeauty.Application.Services;

public class NotificationDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Type { get; set; } = "Info";
    public string Category { get; set; } = "General";
    public string? LinkUrl { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class NotificationFeedDto
{
    public int UnreadCount { get; set; }
    public List<NotificationDto> Items { get; set; } = new();
}

public interface INotificationService
{
    Task<NotificationFeedDto> GetUserNotificationsAsync(int userId, int limit = 30);
    Task<bool> MarkAsReadAsync(int userId, int notificationId);
    Task<int> MarkAllAsReadAsync(int userId);
    Task NotifyRoleAsync(string role, string title, string message, string type, string category, string? linkUrl = null, bool saveChanges = true);
    Task NotifyUserAsync(int userId, string title, string message, string type, string category, string? linkUrl = null, bool saveChanges = true);
    Task NotifyLowStockAndCustomerInterestsAsync(int productId, string productName, string productSlug, int newStock, int lowStockThreshold, bool wasOutOfStock);
}

public class NotificationService : INotificationService
{
    private readonly IApplicationDbContext _context;

    public NotificationService(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<NotificationFeedDto> GetUserNotificationsAsync(int userId, int limit = 30)
    {
        var unreadCount = await _context.Notifications
            .CountAsync(n => n.UserId == userId && !n.IsRead);

        var items = await _context.Notifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(limit)
            .AsNoTracking()
            .Select(n => new NotificationDto
            {
                Id = n.Id,
                Title = n.Title,
                Message = n.Message,
                Type = n.Type,
                Category = n.Category,
                LinkUrl = n.LinkUrl,
                IsRead = n.IsRead,
                CreatedAt = n.CreatedAt
            })
            .ToListAsync();

        return new NotificationFeedDto
        {
            UnreadCount = unreadCount,
            Items = items
        };
    }

    public async Task<bool> MarkAsReadAsync(int userId, int notificationId)
    {
        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId);

        if (notification == null) return false;
        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }
        return true;
    }

    public async Task<int> MarkAllAsReadAsync(int userId)
    {
        var unread = await _context.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync();

        if (unread.Count == 0) return 0;

        var now = DateTime.UtcNow;
        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadAt = now;
        }

        await _context.SaveChangesAsync();
        return unread.Count;
    }

    public async Task NotifyRoleAsync(string role, string title, string message, string type, string category, string? linkUrl = null, bool saveChanges = true)
    {
        var userIds = await _context.Users
            .Where(u => u.IsActive && u.Role == role)
            .Select(u => u.Id)
            .ToListAsync();

        if (userIds.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var uid in userIds)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = uid,
                Title = title,
                Message = message,
                Type = type,
                Category = category,
                LinkUrl = linkUrl,
                IsRead = false,
                CreatedAt = now
            });
        }

        if (saveChanges)
        {
            await _context.SaveChangesAsync();
        }
    }

    public async Task NotifyUserAsync(int userId, string title, string message, string type, string category, string? linkUrl = null, bool saveChanges = true)
    {
        _context.Notifications.Add(new Notification
        {
            UserId = userId,
            Title = title,
            Message = message,
            Type = type,
            Category = category,
            LinkUrl = linkUrl,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        });

        if (saveChanges)
        {
            await _context.SaveChangesAsync();
        }
    }

    public async Task NotifyLowStockAndCustomerInterestsAsync(
        int productId,
        string productName,
        string productSlug,
        int newStock,
        int lowStockThreshold,
        bool wasOutOfStock)
    {
        var now = DateTime.UtcNow;
        var addedAny = false;

        if (wasOutOfStock && newStock > 0)
        {
            var wishlistUserIds = await _context.WishlistItems
                .Where(w => w.ProductId == productId)
                .Select(w => w.UserId)
                .Distinct()
                .ToListAsync();

            foreach (var uid in wishlistUserIds)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = uid,
                    Title = "Back in Stock",
                    Message = $"{productName} from your wishlist is back in stock ({newStock} available).",
                    Type = "Success",
                    Category = "Stock",
                    LinkUrl = $"/product/{productSlug}",
                    IsRead = false,
                    CreatedAt = now
                });
                addedAny = true;
            }
        }

        if (newStock <= lowStockThreshold)
        {
            var alertType = newStock == 0 ? "Alert" : "Warning";
            var adminTitle = newStock == 0 ? $"Out of Stock: {productName}" : $"Low Stock Alert: {productName}";
            var adminMsg = newStock == 0
                ? $"{productName} has 0 units left and needs restocking."
                : $"{productName} is running low with only {newStock} units remaining.";

            await NotifyRoleAsync("Admin", adminTitle, adminMsg, alertType, "Stock", "/admin/inventory", saveChanges: false);
            await NotifyRoleAsync("Sales", adminTitle, $"{productName} has {newStock} units remaining in store.", alertType, "Stock", "/sales", saveChanges: false);
            addedAny = true;

            if (newStock > 0)
            {
                var wishlistUserIds = await _context.WishlistItems
                    .Where(w => w.ProductId == productId)
                    .Select(w => w.UserId)
                    .Distinct()
                    .ToListAsync();

                foreach (var uid in wishlistUserIds)
                {
                    _context.Notifications.Add(new Notification
                    {
                        UserId = uid,
                        Title = "Wishlist Item Low in Stock",
                        Message = $"Hurry! Your favorited '{productName}' only has {newStock} left.",
                        Type = "Warning",
                        Category = "Stock",
                        LinkUrl = $"/product/{productSlug}",
                        IsRead = false,
                        CreatedAt = now
                    });
                }

                var cartUserIds = await _context.CartItems
                    .Where(c => c.ProductId == productId)
                    .Select(c => c.UserId)
                    .Distinct()
                    .ToListAsync();

                foreach (var uid in cartUserIds)
                {
                    _context.Notifications.Add(new Notification
                    {
                        UserId = uid,
                        Title = "Cart Item Low in Stock",
                        Message = $"'{productName}' in your cart only has {newStock} left. Complete checkout soon!",
                        Type = "Warning",
                        Category = "Stock",
                        LinkUrl = "/cart",
                        IsRead = false,
                        CreatedAt = now
                    });
                }
            }
        }

        if (addedAny)
        {
            await _context.SaveChangesAsync();
        }
    }
}
