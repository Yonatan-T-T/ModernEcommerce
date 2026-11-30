using LuminaBeauty.Application.DTOs.Products;

namespace LuminaBeauty.Application.DTOs.Ai;

public class AiChatMessageDto
{
    public string Role { get; set; } = "user"; // "user" or "assistant"
    public string Content { get; set; } = string.Empty;
}

public class AiRecommendRequest
{
    public string Message { get; set; } = string.Empty;
    public string? SkinType { get; set; }
    public string? HairType { get; set; }
    public decimal? MaxBudget { get; set; }
    public string Language { get; set; } = "en";
    public List<AiChatMessageDto> History { get; set; } = new();
}

public class AiProductRecommendationDto
{
    public ProductDto Product { get; set; } = null!;
    public int? RecommendedVariantId { get; set; }
    public int MatchScore { get; set; }
    public string RoutineStep { get; set; } = string.Empty;
    public List<string> Reasons { get; set; } = new();
}

public class AiRecommendResponse
{
    public string Reply { get; set; } = string.Empty;
    public string ProfileSummary { get; set; } = string.Empty;
    public bool UsedLlm { get; set; }
    public List<AiProductRecommendationDto> Recommendations { get; set; } = new();
}
