using System.Security.Cryptography;
using System.Text;

namespace LuminaBeauty.Infrastructure.Services;

/// <summary>
/// Decides which HMAC key signs JWTs. The key must come from configuration
/// (environment variable <c>JwtSettings__Secret</c> or user-secrets), never from source code.
/// </summary>
public static class JwtSecret
{
    /// <summary>HS256 needs at least a 256-bit key.</summary>
    public const int MinimumBytes = 32;

    // Keys that were committed to this repository at some point and must be treated as public.
    private static readonly HashSet<string> KnownLeakedKeys = new(StringComparer.Ordinal)
    {
        "LuminaBeautyUltraSecretLuxuryCosmeticsKey2026!#ExpertEditionVeryLongAndSecureKey",
        "LuminaBeautyUltraSecretLuxuryCosmeticsKey2026!#ExpertEdition"
    };

    /// <summary>
    /// Returns the configured secret if it is usable. In Development, when nothing is configured,
    /// returns a fresh random key (tokens then stop working after a restart). Outside Development,
    /// a missing, short, or previously leaked key throws so the app refuses to start.
    /// </summary>
    public static string Resolve(string? configuredSecret, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(configuredSecret))
        {
            if (isDevelopment)
            {
                return Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            }
            throw new InvalidOperationException(
                "JwtSettings:Secret is not configured. Set the JwtSettings__Secret environment variable " +
                $"to a random value of at least {MinimumBytes} bytes.");
        }

        if (Encoding.UTF8.GetByteCount(configuredSecret) < MinimumBytes)
        {
            throw new InvalidOperationException($"JwtSettings:Secret must be at least {MinimumBytes} bytes long.");
        }

        if (!isDevelopment && KnownLeakedKeys.Contains(configuredSecret))
        {
            throw new InvalidOperationException(
                "JwtSettings:Secret is set to a key that was published in source control. Generate a new secret.");
        }

        return configuredSecret;
    }
}
