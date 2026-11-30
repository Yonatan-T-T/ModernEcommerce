namespace LuminaBeauty.Application.Common.Interfaces;

public interface ILlmRecommendationClient
{
    Task<string?> GenerateJsonAsync(string systemInstruction, string userPrompt, CancellationToken cancellationToken = default);
}
