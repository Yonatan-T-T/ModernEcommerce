using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LuminaBeauty.Application.DTOs.Ai;
using LuminaBeauty.Application.Services;

namespace LuminaBeauty.API.Controllers;

public class AiController : BaseApiController
{
    private readonly IAiRecommendationService _aiService;

    public AiController(IAiRecommendationService aiService)
    {
        _aiService = aiService;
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
