using LuminaBeauty.Application.DTOs.Common;
using LuminaBeauty.Application.Services;

namespace LuminaBeauty.Application.Tests;

public class ReviewRulesTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private static CreateReviewRequest ReviewFor(int productId, int rating = 1) => new()
    {
        ProductId = productId, Rating = rating, AuthorName = "Someone", Title = "Title", Comment = "Comment"
    };

    [Fact]
    public async Task AnonymousReview_IsRejected_AndRatingUnchanged()
    {
        var productId = _db.SeedProduct(stock: 5);

        using var ctx = _db.CreateContext();
        var result = await new ReviewService(ctx).AddReviewAsync(ReviewFor(productId), userId: null);

        Assert.False(result.Succeeded);
        using var check = _db.CreateContext();
        Assert.Empty(check.Reviews);
        Assert.Equal(5.0, check.Products.Single(p => p.Id == productId).Rating);
    }

    [Fact]
    public async Task SignedInReview_IsAccepted()
    {
        var productId = _db.SeedProduct(stock: 5);
        var userId = _db.SeedUser("reviewer@example.com");

        using var ctx = _db.CreateContext();
        var result = await new ReviewService(ctx).AddReviewAsync(ReviewFor(productId, rating: 4), userId);

        Assert.True(result.Succeeded, result.Message);
    }
}
