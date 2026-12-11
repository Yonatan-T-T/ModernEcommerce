using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LuminaBeauty.Application.Common;

namespace LuminaBeauty.Application.Services;

/// <summary>The Telegram user carried in a Mini App's signed launch data.</summary>
public sealed record TelegramWebAppUser(long Id, string? FirstName, string? LastName, string? Username, string? PhotoUrl);

public sealed record TelegramInitDataResult(bool IsValid, TelegramWebAppUser? User, string? Error)
{
    public static TelegramInitDataResult Invalid(string error) => new(false, null, error);
    public static TelegramInitDataResult Valid(TelegramWebAppUser user) => new(true, user, null);
}

/// <summary>
/// Checks <c>Telegram.WebApp.initData</c> the way Telegram documents it
/// (https://core.telegram.org/bots/webapps#validating-data-received-via-the-mini-app):
/// secret = HMAC-SHA256(key "WebAppData", bot token); hash = HMAC-SHA256(secret, data-check-string),
/// where the data-check-string is every received field except <c>hash</c>, sorted by key, as
/// <c>key=value</c> lines joined with '\n'. Only data that passes this check came from Telegram.
/// </summary>
public sealed class TelegramInitDataValidator
{
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);

    private readonly TelegramSettings _settings;
    private readonly TimeProvider _timeProvider;

    public TelegramInitDataValidator(TelegramSettings settings, TimeProvider timeProvider)
    {
        _settings = settings;
        _timeProvider = timeProvider;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_settings.BotToken);

    public TelegramInitDataResult Validate(string? initData)
    {
        if (!IsConfigured)
            return TelegramInitDataResult.Invalid("Telegram sign-in is not configured.");

        if (string.IsNullOrWhiteSpace(initData))
            return TelegramInitDataResult.Invalid("Missing Telegram launch data.");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in initData.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
                return TelegramInitDataResult.Invalid("Malformed Telegram launch data.");

            var key = Decode(pair[..separator]);
            var value = Decode(pair[(separator + 1)..]);
            if (key == null || value == null || !fields.TryAdd(key, value))
                return TelegramInitDataResult.Invalid("Malformed Telegram launch data.");
        }

        if (!fields.TryGetValue("hash", out var receivedHash) || !IsHex(receivedHash, 64))
            return TelegramInitDataResult.Invalid("Telegram launch data is not signed.");

        var dataCheckString = string.Join('\n', fields
            .Where(f => f.Key != "hash")
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => $"{f.Key}={f.Value}"));

        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(_settings.BotToken.Trim()));
        var expectedHash = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));

        if (!CryptographicOperations.FixedTimeEquals(expectedHash, Convert.FromHexString(receivedHash)))
            return TelegramInitDataResult.Invalid("Telegram launch data signature does not match.");

        if (!fields.TryGetValue("auth_date", out var authDateRaw) ||
            !long.TryParse(authDateRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var authDateUnix))
            return TelegramInitDataResult.Invalid("Telegram launch data has no date.");

        var authDate = DateTimeOffset.FromUnixTimeSeconds(authDateUnix);
        var now = _timeProvider.GetUtcNow();
        if (authDate > now + AllowedClockSkew || now - authDate > _settings.MaxAuthAge)
            return TelegramInitDataResult.Invalid("Telegram launch data has expired. Please reopen the shop from Telegram.");

        if (!fields.TryGetValue("user", out var userJson))
            return TelegramInitDataResult.Invalid("Telegram launch data has no user.");

        var user = ParseUser(userJson);
        return user == null
            ? TelegramInitDataResult.Invalid("Telegram launch data has an unreadable user.")
            : TelegramInitDataResult.Valid(user);
    }

    private static TelegramWebAppUser? ParseUser(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("id", out var idElement) ||
                !idElement.TryGetInt64(out var id) || id <= 0)
                return null;

            return new TelegramWebAppUser(
                id,
                GetString(root, "first_name"),
                GetString(root, "last_name"),
                GetString(root, "username"),
                GetString(root, "photo_url"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // Same decoding as the browser's URLSearchParams, which is how Telegram's own examples read initData.
    private static string? Decode(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private static bool IsHex(string value, int length)
        => value.Length == length && value.All(Uri.IsHexDigit);
}
