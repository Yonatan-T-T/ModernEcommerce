using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LuminaBeauty.Application.DTOs.Inventory;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.API.Controllers;

[Authorize(Roles = "Admin,Sales")]
public class InventoryController : BaseApiController
{
    private readonly IInventoryService _inventoryService;

    public InventoryController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [HttpGet("overview")]
    public async Task<IActionResult> GetInventoryOverview()
    {
        var items = await _inventoryService.GetInventoryOverviewAsync();
        if (!IsAdmin)
        {
            foreach (var item in items)
            {
                item.CostPrice = 0;
                foreach (var v in item.Variants)
                {
                    v.CostPrice = 0;
                }
            }
        }
        return Ok(items);
    }

    [HttpGet("low-stock")]
    public async Task<IActionResult> GetLowStockItems()
    {
        var items = await _inventoryService.GetLowStockItemsAsync();
        if (!IsAdmin)
        {
            foreach (var item in items)
            {
                item.CostPrice = 0;
                foreach (var v in item.Variants)
                {
                    v.CostPrice = 0;
                }
            }
        }
        return Ok(items);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("adjust")]
    public async Task<IActionResult> AdjustStock([FromBody] StockAdjustmentRequest request)
    {
        var adminName = CurrentUserDisplayName;
        var result = await _inventoryService.AdjustStockAsync(request, adminName, CurrentUserId);
        if (!result.Succeeded) return BadRequest(result);
        return Ok(result);
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions([FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20, [FromQuery] int? productId = null)
    {
        var result = await _inventoryService.GetTransactionsAsync(pageIndex, pageSize, productId);
        return Ok(result);
    }

    [HttpGet("verifications")]
    public async Task<IActionResult> GetStockVerifications([FromQuery] StockVerificationStatus? status = null)
    {
        var items = await _inventoryService.GetStockVerificationsAsync(status);
        return Ok(items);
    }

    [HttpPost("verifications/{id:int}/review")]
    public async Task<IActionResult> ReviewStockVerification(int id, [FromBody] ReviewStockVerificationRequest request)
    {
        if (!CurrentUserId.HasValue) return Unauthorized();
        var result = await _inventoryService.ReviewStockVerificationAsync(id, request, CurrentUserId.Value, CurrentUserDisplayName);
        if (!result.Succeeded) return BadRequest(result);
        return Ok(result);
    }
}
