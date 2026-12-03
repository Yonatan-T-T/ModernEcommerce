using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LuminaBeauty.Application.Services;

namespace LuminaBeauty.API.Controllers;

[Authorize]
public class NotificationsController : BaseApiController
{
    private readonly INotificationService _notificationService;

    public NotificationsController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    [HttpGet]
    public async Task<IActionResult> GetMyNotifications([FromQuery] int limit = 30)
    {
        if (!CurrentUserId.HasValue) return Unauthorized();
        var feed = await _notificationService.GetUserNotificationsAsync(CurrentUserId.Value, limit);
        return Ok(feed);
    }

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        if (!CurrentUserId.HasValue) return Unauthorized();
        var ok = await _notificationService.MarkAsReadAsync(CurrentUserId.Value, id);
        if (!ok) return NotFound();
        return Ok(new { succeeded = true });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        if (!CurrentUserId.HasValue) return Unauthorized();
        var count = await _notificationService.MarkAllAsReadAsync(CurrentUserId.Value);
        return Ok(new { succeeded = true, markedCount = count });
    }
}
