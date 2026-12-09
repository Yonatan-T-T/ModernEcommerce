using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LuminaBeauty.Application.DTOs.Ai;
using LuminaBeauty.Application.Services;

namespace LuminaBeauty.API.Controllers;

public class AiController : BaseApiController
{
    private readonly IAiRecommendationService _aiService;
    private readonly IProductDescriptionService _descriptionService;

    public AiController(IAiRecommendationService aiService, IProductDescriptionService descriptionService)
    {
        _aiService = aiService;
        _descriptionService = descriptionService;
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("ai")]
    [HttpPost("product-description")]
    public async Task<IActionResult> GenerateProductDescription(
        [FromBody] GenerateProductDescriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200)
            return BadRequest(new { message = "Enter a product name (up to 200 characters) before generating a description." });

        var result = await _descriptionService.GenerateAsync(request, cancellationToken);
        if (result == null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "The AI writer is unavailable right now. Check the AI API key or try again later." });

        return Ok(result);
    }

    [AllowAnonymous]
    [EnableRateLimiting("ai")]
    [HttpPost("recommend")]
    public async Task<IActionResult> Recommend([FromBody] AiRecommendRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Message) &&
            string.IsNullOrWhiteSpace(request.SkinType) &&
            string.IsNullOrWhiteSpace(request.HairType))
        {
            return BadRequest(new { message = "Please describe your skin or hair concern, or select a profile option." });
        }

        var result = await _aiService.GetRecommendationsAsync(request, cancellationToken);
        return Ok(result);
    }
}
