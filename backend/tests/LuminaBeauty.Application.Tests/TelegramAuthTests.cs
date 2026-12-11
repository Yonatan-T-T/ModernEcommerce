using System.Security.Cryptography;
using System.Text;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Auth;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

public class TelegramAuthTests
{
    private const string BotToken = "123456:TEST-bot-token";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeJwt : IJwtTokenService
    {
        public string GenerateToken(User user) => $"token-for-{user.Id}";
    }

    private sealed class FakeHasher : IPasswordHasher
    {
        public string HashPassword(string password) => "hashed:" + password;
        public bool VerifyPassword(string password, string passwordHash) => passwordHash == "hashed:" + password;
    }

    private static TelegramInitDataValidator Validator(string botToken = BotToken)
        => new(new TelegramSettings { BotToken = botToken }, new FixedTimeProvider(Now));

    /// <summary>Builds initData the way Telegram does: URL-encoded fields plus a hash over the sorted fields.</summary>
    private static string SignedInitData(
        long userId = 42,
        string firstName = "Selam",
        DateTimeOffset? authDate = null,
        string botToken = BotToken)
    {
        var fields = new Dictionary<string, string>
        {
            ["query_id"] = "AAHdF6IQAAAAAN0XohDhrOrc",
            ["user"] = $"{{\"id\":{userId},\"first_name\":\"{firstName}\",\"last_name\":\"T\",\"username\":\"selam_t\",\"language_code\":\"en\"}}",
            ["auth_date"] = (authDate ?? Now.AddMinutes(-1)).ToUnixTimeSeconds().ToString(),
            ["signature"] = "c2lnbmF0dXJl"
        };

        var dataCheckString = string.Join('\n', fields.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));
        var secret = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken));
        var hash = Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();

        return string.Join('&', fields.Select(f => $"{f.Key}={Uri.EscapeDataString(f.Value)}")) + $"&hash={hash}";
    }

    [Fact]
    public void Valid_init_data_is_accepted_and_user_is_read()
    {
        var result = Validator().Validate(SignedInitData());

        Assert.True(result.IsValid, result.Error);
        Assert.Equal(42, result.User!.Id);
        Assert.Equal("Selam", result.User.FirstName);
        Assert.Equal("selam_t", result.User.Username);
    }

    [Fact]
    public void Tampered_user_is_rejected()
    {
        var tampered = SignedInitData().Replace("%22id%22%3A42", "%22id%22%3A43");
        Assert.False(Validator().Validate(tampered).IsValid);
    }

    [Fact]
    public void Data_signed_with_another_bot_token_is_rejected()
    {
        Assert.False(Validator().Validate(SignedInitData(botToken: "999:OTHER")).IsValid);
    }

    [Fact]
    public void Expired_data_is_rejected()
    {
        Assert.False(Validator().Validate(SignedInitData(authDate: Now.AddHours(-25))).IsValid);
    }

    [Fact]
    public void Data_from_the_future_is_rejected()
    {
        Assert.False(Validator().Validate(SignedInitData(authDate: Now.AddHours(1))).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("user=%7B%22id%22%3A1%7D&auth_date=1")]
    [InlineData("hash=zz")]
    [InlineData("a=1&a=2&hash=0000000000000000000000000000000000000000000000000000000000000000")]
    public void Malformed_or_unsigned_data_is_rejected(string initData)
    {
        Assert.False(Validator().Validate(initData).IsValid);
    }

    [Fact]
    public void Validator_is_off_without_a_bot_token()
    {
        var validator = Validator(botToken: "");
        Assert.False(validator.IsConfigured);
        Assert.False(validator.Validate(SignedInitData()).IsValid);
    }

    private static TelegramAuthService Service(LuminaBeauty.Infrastructure.Persistence.ApplicationDbContext ctx, string botToken = BotToken)
        => new(ctx, new FakeHasher(), new FakeJwt(), Validator(botToken));

    [Fact]
    public async Task First_visit_creates_a_customer_and_later_visits_reuse_it()
    {
        using var db = new TestDatabase();

        int firstId;
        using (var ctx = db.CreateContext())
        {
            var first = await Service(ctx).LoginAsync(new TelegramLoginRequest { InitData = SignedInitData() });
            Assert.True(first.Succeeded, string.Join(", ", first.Errors));
            Assert.Equal("Selam T", first.Data!.User.FullName);
            Assert.Equal("Customer", first.Data.User.Role);
            firstId = first.Data.User.Id;
        }

        using (var ctx = db.CreateContext())
        {
            var second = await Service(ctx).LoginAsync(new TelegramLoginRequest { InitData = SignedInitData() });
            Assert.True(second.Succeeded);
            Assert.Equal(firstId, second.Data!.User.Id);
        }

        using (var ctx = db.CreateContext())
        {
            var users = await ctx.Users.Where(u => u.TelegramUserId == 42).ToListAsync();
            var user = Assert.Single(users);
            Assert.EndsWith("@" + TelegramAuthService.PlaceholderEmailDomain, user.Email);
        }
    }

    [Fact]
    public async Task Deactivated_telegram_customer_cannot_sign_in()
    {
        using var db = new TestDatabase();
        using (var ctx = db.CreateContext())
        {
            await Service(ctx).LoginAsync(new TelegramLoginRequest { InitData = SignedInitData() });
            var user = await ctx.Users.SingleAsync(u => u.TelegramUserId == 42);
            user.IsActive = false;
            await ctx.SaveChangesAsync();
        }

        using (var ctx = db.CreateContext())
        {
            var result = await Service(ctx).LoginAsync(new TelegramLoginRequest { InitData = SignedInitData() });
            Assert.False(result.Succeeded);
        }
    }

    [Fact]
    public async Task Markup_in_telegram_name_is_not_stored()
    {
        using var db = new TestDatabase();
        using var ctx = db.CreateContext();
        var result = await Service(ctx).LoginAsync(new TelegramLoginRequest
        {
            InitData = SignedInitData(firstName: "<script>x</script>")
        });

        Assert.True(result.Succeeded);
        Assert.DoesNotContain("<", result.Data!.User.FullName);
    }

    [Fact]
    public async Task Sign_in_is_refused_when_the_bot_token_is_not_set()
    {
        using var db = new TestDatabase();
        using var ctx = db.CreateContext();
        var result = await Service(ctx, botToken: "").LoginAsync(new TelegramLoginRequest { InitData = SignedInitData() });
        Assert.False(result.Succeeded);
        Assert.Empty(await ctx.Users.ToListAsync());
    }
}
