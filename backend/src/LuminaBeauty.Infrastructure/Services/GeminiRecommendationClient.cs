using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using LuminaBeauty.Application.Common.Interfaces;

namespace LuminaBeauty.Infrastructure.Services;

public class GeminiRecommendationClient : ILlmRecommendationClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GeminiRecommendationClient> _logger;

    public GeminiRecommendationClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<GeminiRecommendationClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string?> GenerateJsonAsync(
        string systemInstruction,
        string userPrompt,
        CancellationToken cancellationToken = default)
    {
        var apiKey = _configuration["AiSettings:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        var configuredModel = _configuration["AiSettings:Model"];
        var candidateModels = new List<string>();
        if (!string.IsNullOrWhiteSpace(configuredModel))
            candidateModels.Add(configuredModel.Trim());

        foreach (var fallbackModel in new[] { "gemini-3-flash-preview", "gemini-3.1-flash-lite-preview", "gemini-flash-latest" })
        {
            if (!candidateModels.Contains(fallbackModel, StringComparer.OrdinalIgnoreCase))
                candidateModels.Add(fallbackModel);
        }

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = systemInstruction } }
            },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = userPrompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.4,
                responseMimeType = "application/json"
            }
        };

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);

        foreach (var model in candidateModels)
        {
            try
            {
                var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(apiKey.Trim())}";
                using var httpResponse = await client.PostAsJsonAsync(url, payload, cancellationToken);
                if (!httpResponse.IsSuccessStatusCode)
                {
                    var errBody = await httpResponse.Content.ReadAsStringAsync(cancellationToken);
                    _logger.LogWarning("Gemini model {Model} returned {StatusCode}: {Body}", model, httpResponse.StatusCode, errBody);
                    continue;
                }

                using var doc = await JsonDocument.ParseAsync(await httpResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                    candidates.GetArrayLength() > 0 &&
                    candidates[0].TryGetProperty("content", out var content) &&
                    content.TryGetProperty("parts", out var parts) &&
                    parts.GetArrayLength() > 0 &&
                    parts[0].TryGetProperty("text", out var textElem))
                {
                    var text = textElem.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;
                }

                _logger.LogWarning("Gemini model {Model} returned an unexpected or empty payload.", model);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gemini model {Model} request failed; trying next fallback.", model);
            }
        }

        return null;
    }
}
