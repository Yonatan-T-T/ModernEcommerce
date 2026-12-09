using System.Text.Json;
using Microsoft.Extensions.Logging;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Ai;

namespace LuminaBeauty.Application.Services;

public interface IProductDescriptionService
{
    /// <summary>
    /// Asks the LLM for a short and a full product description based on the product name.
    /// Returns null when no LLM is configured or the model gave no usable answer.
    /// </summary>
    Task<GenerateProductDescriptionResponse?> GenerateAsync(
        GenerateProductDescriptionRequest request,
        CancellationToken cancellationToken = default);
}

public class ProductDescriptionService : IProductDescriptionService
{
    private const int MaxShortLength = 160;
    private const int MaxDescriptionLength = 1500;

    private readonly ILlmRecommendationClient _llmClient;
    private readonly ILogger<ProductDescriptionService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string SystemInstruction =
        "You are a copywriter for Lumina Beauty, a premium skincare, haircare and cosmetics store. " +
        "Write product copy for the storefront in English. Be accurate and elegant, not hype-heavy. " +
        "Do not invent specific clinical results, certifications, percentages or ingredients that the product name does not imply. " +
        "Do not include the price. " +
        "Respond ONLY with JSON of the form {\"shortDescription\": string, \"description\": string}. " +
        "shortDescription: one sentence, at most 140 characters. " +
        "description: 2 short paragraphs (separated by a blank line) covering what the product is, who it is for, and its key benefits, at most 900 characters.";

    public ProductDescriptionService(
        ILlmRecommendationClient llmClient,
        ILogger<ProductDescriptionService> logger)
    {
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<GenerateProductDescriptionResponse?> GenerateAsync(
        GenerateProductDescriptionRequest request,
        CancellationToken cancellationToken = default)
    {
        var prompt = $"Product name: {request.Name.Trim()}";
        if (!string.IsNullOrWhiteSpace(request.CategoryName))
            prompt += $"\nCategory: {request.CategoryName.Trim()}";
        if (!string.IsNullOrWhiteSpace(request.BrandName))
            prompt += $"\nBrand: {request.BrandName.Trim()}";

        var raw = await _llmClient.GenerateJsonAsync(SystemInstruction, prompt, cancellationToken);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            var parsed = JsonSerializer.Deserialize<GenerateProductDescriptionResponse>(StripCodeFence(raw), JsonOptions);
            if (parsed == null || string.IsNullOrWhiteSpace(parsed.Description))
                return null;

            return new GenerateProductDescriptionResponse
            {
                ShortDescription = Truncate(parsed.ShortDescription?.Trim() ?? string.Empty, MaxShortLength),
                Description = Truncate(parsed.Description.Trim(), MaxDescriptionLength)
            };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "LLM returned invalid JSON for product description.");
            return null;
        }
    }

    private static string StripCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```"))
            return trimmed;

        var firstNewline = trimmed.IndexOf('\n');
        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        return firstNewline >= 0 && lastFence > firstNewline
            ? trimmed[(firstNewline + 1)..lastFence].Trim()
            : trimmed;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max].TrimEnd();
}
