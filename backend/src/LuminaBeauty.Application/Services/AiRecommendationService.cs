using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Ai;
using LuminaBeauty.Application.DTOs.Products;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Domain.Enums;

namespace LuminaBeauty.Application.Services;

public interface IAiRecommendationService
{
    Task<AiRecommendResponse> GetRecommendationsAsync(AiRecommendRequest request, CancellationToken cancellationToken = default);
}

public class AiRecommendationService : IAiRecommendationService
{
    private readonly IApplicationDbContext _context;
    private readonly ILlmRecommendationClient _llmClient;
    private readonly ILogger<AiRecommendationService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public AiRecommendationService(
        IApplicationDbContext context,
        ILlmRecommendationClient llmClient,
        ILogger<AiRecommendationService> logger)
    {
        _context = context;
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<AiRecommendResponse> GetRecommendationsAsync(
        AiRecommendRequest request,
        CancellationToken cancellationToken = default)
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images)
            .Include(p => p.Variants)
            .Where(p => p.IsActive)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var inStockProducts = products
            .Where(p => p.StockQuantity > 0 || p.Variants.Any(v => v.IsActive && v.StockQuantity > 0))
            .ToList();

        var catalog = inStockProducts.Count > 0 ? inStockProducts : products;
        if (catalog.Count == 0)
        {
            return new AiRecommendResponse
            {
                Reply = request.Language == "am"
                    ? "በአሁኑ ጊዜ ምንም ንቁ ምርቶች አልተገኙም።"
                    : "There are currently no active products in the catalog to recommend.",
                ProfileSummary = "Catalog Empty",
                UsedLlm = false
            };
        }

        try
        {
            var llmResponse = await CallLlmAsync(catalog, request, cancellationToken);
            if (llmResponse != null && !string.IsNullOrWhiteSpace(llmResponse.Reply))
            {
                llmResponse.UsedLlm = true;
                return llmResponse;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "LLM AI recommendation call failed; falling back to intelligent catalog matcher.");
        }

        return BuildIntelligentFallback(catalog, request);
    }

    private async Task<AiRecommendResponse?> CallLlmAsync(
        List<Product> catalog,
        AiRecommendRequest request,
        CancellationToken cancellationToken)
    {

        var compactCatalog = catalog.Select(p => new
        {
            id = p.Id,
            name = p.Name,
            category = p.Category?.Name ?? "",
            brand = p.Brand?.Name ?? "",
            skinType = p.SkinType.ToString(),
            priceEtb = p.Price,
            rating = p.Rating,
            shortDescription = p.ShortDescription,
            ingredients = p.Ingredients,
            howToUse = p.HowToUse,
            variants = p.Variants.Where(v => v.IsActive && v.StockQuantity > 0).Select(v => new
            {
                id = v.Id,
                name = v.VariantName,
                size = v.Size,
                shade = v.Shade,
                priceEtb = v.Price
            })
        });

        var langInstruction = request.Language == "am"
            ? "Respond in natural, polite Amharic (አማርኛ) for reply, profileSummary, routineStep, and reasons."
            : "Respond in warm, concise, expert English.";

        var systemInstruction = $@"You are Lumina AI, a warm, intelligent skincare, haircare, makeup, and fragrance advisor for Lumina Beauty (currency: ETB).
{langInstruction}
IMPORTANT RULES:
1. Have a natural conversation! If the customer only greets you (e.g. ""Hi"", ""Hello"", ""Hey"", ""Selam""), says thanks, asks who you are, or asks a general beauty/skincare question without asking for products yet, reply naturally and helpfully and return an EMPTY ""recommendations"": [] array. Do NOT force product recommendations on greetings or general chat.
2. ONLY include 1 to 3 REAL products from the provided catalog JSON in ""recommendations"" when the customer asks for product recommendations, describes a skin/hair/beauty concern or goal (e.g. dry skin, acne, frizz, matte lipstick, gift, budget), or has specified a skin/hair type or budget looking for matches.
3. Never invent product IDs or ingredients not present in the catalog.
Return ONLY valid JSON matching this exact schema:
{{
  ""reply"": ""Warm, concise, helpful conversational response."",
  ""profileSummary"": ""Short 2-5 word summary (e.g. Beauty Consultation, Dry Skin • Hydration, or General Chat)"",
  ""recommendations"": [
    {{
      ""productId"": 1,
      ""recommendedVariantId"": 2,
      ""matchScore"": 96,
      ""routineStep"": ""Targeted Treatment"",
      ""reasons"": [
        ""Specific reason referencing their concern and this product's ingredients/benefits."",
        ""Second concise reason.""
      ]
    }}
  ]
}}";

        var historyText = request.History.Count > 0
            ? string.Join("\n", request.History.TakeLast(6).Select(h => $"{h.Role.ToUpperInvariant()}: {h.Content}"))
            : "None";

        var userPrompt = $@"Customer Profile Hints:
- Skin Type: {request.SkinType ?? "Not specified"}
- Hair Type: {request.HairType ?? "Not specified"}
- Max Budget (ETB): {(request.MaxBudget.HasValue ? request.MaxBudget.Value.ToString("0.##") : "Not specified")}

Recent Conversation:
{historyText}

Customer Message:
{request.Message}

Live Product Catalog JSON:
{JsonSerializer.Serialize(compactCatalog)}";

        var text = await _llmClient.GenerateJsonAsync(systemInstruction, userPrompt, cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var cleanedJson = text.Trim();
        if (cleanedJson.StartsWith("```"))
        {
            cleanedJson = Regex.Replace(cleanedJson, @"^```(?:json)?\s*|\s*```$", "", RegexOptions.IgnoreCase).Trim();
        }

        var parsed = JsonSerializer.Deserialize<LlmJsonPayload>(cleanedJson, JsonOptions);
        if (parsed == null)
            return null;

        var productLookup = catalog.ToDictionary(p => p.Id);
        var mapped = new List<AiProductRecommendationDto>();

        foreach (var item in parsed.Recommendations.Take(3))
        {
            if (!productLookup.TryGetValue(item.ProductId, out var product))
                continue;

            int? validVariantId = null;
            if (item.RecommendedVariantId.HasValue && product.Variants.Any(v => v.Id == item.RecommendedVariantId.Value && v.IsActive))
            {
                validVariantId = item.RecommendedVariantId.Value;
            }
            else
            {
                validVariantId = product.Variants.FirstOrDefault(v => v.IsActive && v.StockQuantity > 0)?.Id;
            }

            mapped.Add(new AiProductRecommendationDto
            {
                Product = MapProductDto(product),
                RecommendedVariantId = validVariantId,
                MatchScore = Math.Clamp(item.MatchScore, 75, 99),
                RoutineStep = string.IsNullOrWhiteSpace(item.RoutineStep) ? "Curated Match" : item.RoutineStep,
                Reasons = item.Reasons.Where(r => !string.IsNullOrWhiteSpace(r)).Take(3).ToList()
            });
        }

        return new AiRecommendResponse
        {
            Reply = parsed.Reply,
            ProfileSummary = string.IsNullOrWhiteSpace(parsed.ProfileSummary)
                ? (mapped.Count > 0 ? "Personalized AI Match" : "Lumina AI Concierge")
                : parsed.ProfileSummary,
            Recommendations = mapped
        };
    }

    private static AiRecommendResponse BuildIntelligentFallback(List<Product> catalog, AiRecommendRequest request)
    {
        var rawMsg = (request.Message ?? string.Empty).Trim();
        var msgLower = rawMsg.ToLowerInvariant();
        var isAmharic = request.Language == "am";

        // 1. Handle greetings, thanks, and casual conversation without forcing product cards
        var isGreeting = Regex.IsMatch(msgLower, @"^(hi+|hello+|hey+|good\s*(morning|afternoon|evening)|selam|hola|yo|ሰላም|ሃይ|ጤና\s*ይስጥልኝ)[!.,?\s]*$");
        var isThanks = Regex.IsMatch(msgLower, @"^(thanks?|thank\s*you|thx|ty|አመሰግናለሁ)[!.,?\s]*$");
        var isSmallTalk = Regex.IsMatch(msgLower, @"^(how\s+are\s+you|who\s+are\s+you|what\s+can\s+you\s+do|help|ok|okay|cool|nice|great|bye|goodbye)[!.,?\s]*$");

        var hasProfileHint = !string.IsNullOrWhiteSpace(request.SkinType)
            || !string.IsNullOrWhiteSpace(request.HairType)
            || request.MaxBudget.HasValue;

        var hasProductOrConcernIntent = hasProfileHint || Regex.IsMatch(
            msgLower,
            @"recommend|suggest|looking\s+for|need\s+a|want\s+to\s+buy|best\s+|routine|under\s+\d+|budget|price|skin|face|dry|oily|acne|pore|wrinkle|aging|serum|cream|cleanser|moisturizer|sensitive|redness|glow|dark\s*spot|hair|frizz|scalp|curl|oil|makeup|foundation|lipstick|lip|shade|perfume|parfum|scent|fragrance|ቆዳ|ፀጉር|ሜካፕ|ሽቶ");

        if (isGreeting)
        {
            return new AiRecommendResponse
            {
                Reply = isAmharic
                    ? "ሰላም! እኔ ሉሚና AI ነኝ — የቆዳ እንክብካቤ፣ የፀጉር፣ የሜካፕ እና የሽቶ አማካሪዎ። ዛሬ በምን ልርዳዎ? የቆዳ/ፀጉር አይነትዎን ወይም የሚፈልጉትን ምርት ሊነግሩኝ ይችላሉ።"
                    : "Hi there! I'm Lumina AI, your personal beauty and skincare concierge. How can I help you today? Feel free to ask me any skincare question or tell me your skin/hair goals if you'd like product recommendations.",
                ProfileSummary = isAmharic ? "ሉሚና AI" : "Lumina AI Concierge",
                UsedLlm = false
            };
        }

        if (isThanks)
        {
            return new AiRecommendResponse
            {
                Reply = isAmharic
                    ? "በጣም አመሰግናለሁ! ሌላ ጥያቄ ካለዎት ወይም ተጨማሪ ምክር ከፈለጉ በማንኛውም ጊዜ ይጠይቁኝ።"
                    : "You're very welcome! Let me know anytime if you have another beauty question or want personalized product picks.",
                ProfileSummary = isAmharic ? "ሉሚና AI" : "Lumina AI Concierge",
                UsedLlm = false
            };
        }

        if (isSmallTalk || !hasProductOrConcernIntent)
        {
            return new AiRecommendResponse
            {
                Reply = isAmharic
                    ? "እኔ ስለ ቆዳ እንክብካቤ፣ ፀጉር፣ ሜካፕ እና ሽቶ ጥያቄዎችን መመለስ እና ለእርስዎ የሚስማሙ ምርቶችን መምረጥ እችላለሁ። ምን ማወቅ ይፈልጋሉ? (ለምሳሌ፡ 'ለደረቅ ቆዳ ምን ይስማማል?' ወይም 'የዕለት ተዕለት የቆዳ እንክብካቤ ቅደም ተከተል ምንድን ነው?')"
                    : "I'm doing great and ready to help! You can ask me general beauty questions (like how to layer serums or what ingredients suit sensitive skin), or tell me your skin/hair type and budget whenever you want personalized product recommendations.",
                ProfileSummary = isAmharic ? "ሉሚና AI" : "Beauty Consultation",
                UsedLlm = false
            };
        }

        var query = $"{request.Message} {request.SkinType} {request.HairType}".ToLowerInvariant();

        // Detect budget from message if not explicitly passed
        decimal? maxBudget = request.MaxBudget;
        if (!maxBudget.HasValue)
        {
            var budgetMatch = Regex.Match(query, @"(?:under|below|less than|max|budget|etb)\s*(\d+(?:\.\d+)?)");
            if (budgetMatch.Success && decimal.TryParse(budgetMatch.Groups[1].Value, out var parsedBudget))
            {
                maxBudget = parsedBudget;
            }
        }

        var wantsHair = Regex.IsMatch(query, @"hair|frizz|scalp|curl|split|shine|body|oil|ፀጉር");
        var wantsSkin = Regex.IsMatch(query, @"skin|face|dry|oily|acne|pore|wrinkle|aging|line|serum|cream|sensitive|redness|glow|dark spot|ቆዳ");
        var wantsMakeup = Regex.IsMatch(query, @"makeup|foundation|lipstick|lip|coverage|shade|ሜካፕ");
        var wantsFragrance = Regex.IsMatch(query, @"perfume|parfum|scent|fragrance|smell|ሽቶ");

        var scored = catalog.Select(p =>
        {
            int score = 70;
            var reasons = new List<string>();
            var blob = $"{p.Name} {p.ShortDescription} {p.Description} {p.Ingredients} {p.Category?.Name}".ToLowerInvariant();
            var cat = (p.Category?.Name ?? "").ToLowerInvariant();

            if (wantsHair && (cat.Contains("hair") || cat.Contains("body") || blob.Contains("hair")))
            {
                score += 18;
                reasons.Add(isAmharic
                    ? "በማሩላ እና አርጋን ዘይቶች ፀጉርን ያለስልሳል፣ ብሩህነትን ይጨምራል።"
                    : "Rich in cold-pressed marula & argan oils to tame frizz and boost hair luster.");
            }
            if (wantsSkin && cat.Contains("skincare"))
            {
                score += 14;
            }
            if (wantsMakeup && cat.Contains("makeup"))
            {
                score += 16;
            }
            if (wantsFragrance && cat.Contains("fragrance"))
            {
                score += 18;
            }

            if (query.Contains("dry") || query.Contains("hydrat") || query.Contains("flaky") || query.Contains("moisture") || query.Contains("ደረቅ"))
            {
                if (p.SkinType == SkinType.Dry || Regex.IsMatch(blob, @"hyaluronic|ceramide|shea|squalane|moisture|oil|creme"))
                {
                    score += 10;
                    reasons.Add(isAmharic
                        ? "ጥልቅ እርጥበት በመስጠት የቆዳ/ፀጉር መድረቅን ይከላከላል።"
                        : "Delivers deep barrier hydration with moisture-locking actives.");
                }
            }

            if (query.Contains("oily") || query.Contains("pore") || query.Contains("acne") || query.Contains("shine") || query.Contains("ቅባታማ"))
            {
                if (p.SkinType == SkinType.Oily || p.SkinType == SkinType.Combination || Regex.IsMatch(blob, @"niacinamide|weightless|serum|absorbs immediately"))
                {
                    score += 10;
                    reasons.Add(isAmharic
                        ? "ክብደት የሌለው እና ቀዳዳዎችን የማይዘጋ ቀመር ነው።"
                        : "Weightless, non-comedogenic texture balances excess oil without heaviness.");
                }
            }

            if (query.Contains("sensitive") || query.Contains("redness") || query.Contains("gentle") || query.Contains("irritat") || query.Contains("ስሱ"))
            {
                if (p.SkinType == SkinType.Sensitive || Regex.IsMatch(blob, @"rose|ceramide|free from|paraben|gentle|silk"))
                {
                    score += 10;
                    reasons.Add(isAmharic
                        ? "ለስሱ ቆዳ ተስማሚ የሆነ እና ከጠንካራ ኬሚካሎች ነፃ ቀመር።"
                        : "Gentle, paraben-free formulation suited for sensitive or reactive skin.");
                }
            }

            if (query.Contains("aging") || query.Contains("wrinkle") || query.Contains("line") || query.Contains("firm"))
            {
                if (Regex.IsMatch(blob, @"peptide|youth|firm|gold|ceramide"))
                {
                    score += 11;
                    reasons.Add(isAmharic
                        ? "የቆዳ መሸብሸብን ለመቀነስ እና ጥንካሬን ለመመለስ በፔፕታይድ የተቀመመ።"
                        : "Powered by multi-peptides to visibly smooth fine lines and improve firmness.");
                }
            }

            if (query.Contains("glow") || query.Contains("dull") || query.Contains("bright") || query.Contains("radiance"))
            {
                if (Regex.IsMatch(blob, @"radiance|luminous|niacinamide|pearl|gold|satin"))
                {
                    score += 9;
                    reasons.Add(isAmharic
                        ? "የቆዳን ብሩህነት እና ተፈጥሯዊ ውበት ያጎላል።"
                        : "Enhances natural luminosity and evens out dull skin tone.");
                }
            }

            var bestVariant = p.Variants
                .Where(v => v.IsActive && v.StockQuantity > 0)
                .OrderBy(v => maxBudget.HasValue ? Math.Abs(v.Price - maxBudget.Value) : v.Price)
                .FirstOrDefault();

            var effectivePrice = bestVariant?.Price ?? p.Price;
            if (maxBudget.HasValue)
            {
                if (effectivePrice <= maxBudget.Value) score += 6;
                else score -= 8;
            }

            if (reasons.Count == 0)
            {
                reasons.Add(isAmharic
                    ? $"በደንበኞች {p.Rating:0.0}★ ደረጃ የተሰጠው ምርጥ የሉሚና ምርት።"
                    : $"Top-rated {p.Category?.Name ?? "Lumina"} formula ({p.Rating:0.0}★ from {p.ReviewCount} reviews).");
            }

            if (reasons.Count == 1 && !string.IsNullOrWhiteSpace(p.ShortDescription))
            {
                reasons.Add(p.ShortDescription);
            }

            return new
            {
                Product = p,
                BestVariantId = bestVariant?.Id,
                Score = Math.Clamp(score, 76, 98),
                Reasons = reasons.Take(3).ToList()
            };
        })
        .OrderByDescending(x => x.Score)
        .ThenByDescending(x => x.Product.Rating)
        .Take(3)
        .ToList();

        var recommendations = scored.Select(x => new AiProductRecommendationDto
        {
            Product = MapProductDto(x.Product),
            RecommendedVariantId = x.BestVariantId,
            MatchScore = x.Score,
            RoutineStep = x.Product.Category?.Name ?? "Recommended",
            Reasons = x.Reasons
        }).ToList();

        var profileParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(request.SkinType)) profileParts.Add($"{request.SkinType} Skin");
        if (!string.IsNullOrWhiteSpace(request.HairType)) profileParts.Add($"{request.HairType} Hair");
        if (wantsHair && profileParts.Count == 0) profileParts.Add("Hair Nourishment");
        if (wantsSkin && profileParts.Count == 0) profileParts.Add("Skincare Ritual");
        if (profileParts.Count == 0) profileParts.Add("Personalized Beauty Profile");

        var reply = isAmharic
            ? $"በገለጹት ፍላጎት መሰረት ከሉሚና ቢዩቲ ምርቶች ውስጥ {recommendations.Count} በጣም ተስማሚ ምርቶችን መርጠንልዎታል። እያንዳንዱን ምርት ለምን እንደተመረጠ ከታች ማየት እና በቀጥታ ወደ ቦርሳዎ መጨመር ይችላሉ።"
            : $"Based on what you shared, I selected {recommendations.Count} high-compatibility formulas from our live catalog. Each card explains why it fits your needs, and you can add any pick straight to your bag.";

        return new AiRecommendResponse
        {
            Reply = reply,
            ProfileSummary = string.Join(" • ", profileParts),
            UsedLlm = false,
            Recommendations = recommendations
        };
    }

    private static ProductDto MapProductDto(Product p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Slug = p.Slug,
        ShortDescription = p.ShortDescription,
        Description = p.Description,
        Sku = p.Sku,
        Price = p.Price,
        CostPrice = 0, // Never expose cost price in public AI responses
        CompareAtPrice = p.CompareAtPrice,
        WeightGrams = p.WeightGrams,
        CategoryId = p.CategoryId,
        CategoryName = p.Category?.Name ?? string.Empty,
        BrandId = p.BrandId,
        BrandName = p.Brand?.Name ?? string.Empty,
        SkinType = p.SkinType,
        Ingredients = p.Ingredients,
        HowToUse = p.HowToUse,
        StockQuantity = p.StockQuantity,
        LowStockThreshold = p.LowStockThreshold,
        IsActive = p.IsActive,
        IsFeatured = p.IsFeatured,
        IsBestSeller = p.IsBestSeller,
        Rating = p.Rating,
        ReviewCount = p.ReviewCount,
        PrimaryImageUrl = p.Images.FirstOrDefault(i => i.IsPrimary)?.ImageUrl ?? p.Images.FirstOrDefault()?.ImageUrl,
        Images = p.Images.Select(i => new ProductImageDto
        {
            Id = i.Id,
            ImageUrl = i.ImageUrl,
            AltText = i.AltText,
            IsPrimary = i.IsPrimary,
            DisplayOrder = i.DisplayOrder
        }).ToList(),
        Variants = p.Variants.Select(v => new ProductVariantDto
        {
            Id = v.Id,
            ProductId = v.ProductId,
            Sku = v.Sku,
            VariantName = v.VariantName,
            Size = v.Size,
            Shade = v.Shade,
            ShadeColorHex = v.ShadeColorHex,
            Price = v.Price,
            CostPrice = 0,
            WeightGrams = v.WeightGrams,
            StockQuantity = v.StockQuantity,
            IsActive = v.IsActive
        }).ToList()
    };

    private class LlmJsonPayload
    {
        public string Reply { get; set; } = string.Empty;
        public string ProfileSummary { get; set; } = string.Empty;
        public List<LlmRecommendationItem> Recommendations { get; set; } = new();
    }

    private class LlmRecommendationItem
    {
        public int ProductId { get; set; }
        public int? RecommendedVariantId { get; set; }
        public int MatchScore { get; set; } = 90;
        public string RoutineStep { get; set; } = string.Empty;
        public List<string> Reasons { get; set; } = new();
    }
}
