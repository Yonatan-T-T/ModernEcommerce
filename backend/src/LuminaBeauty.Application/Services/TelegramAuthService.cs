using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.DTOs.Auth;
using LuminaBeauty.Domain.Entities;

namespace LuminaBeauty.Application.Services;

public interface ITelegramAuthService
{
    Task<Result<AuthResponse>> LoginAsync(TelegramLoginRequest request);
}

/// <summary>
/// Signs in a customer who opened the store as a Telegram Mini App. The first visit creates a
/// Customer account linked to the Telegram id; later visits sign in to that same account.
/// Email/password sign-in is untouched.
/// </summary>
public class TelegramAuthService : ITelegramAuthService
{
    /// <summary>Placeholder email domain for Telegram-only accounts (.invalid is reserved and never delivers).</summary>
    public const string PlaceholderEmailDomain = "telegram.luminabeauty.invalid";

    private readonly IApplicationDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly TelegramInitDataValidator _validator;

    public TelegramAuthService(
        IApplicationDbContext context,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtTokenService,
        TelegramInitDataValidator validator)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
        _validator = validator;
    }

    public async Task<Result<AuthResponse>> LoginAsync(TelegramLoginRequest request)
    {
        if (!_validator.IsConfigured)
            return Result<AuthResponse>.Failure("Telegram sign-in is not available on this store yet.");

        var validation = _validator.Validate(request.InitData);
        if (!validation.IsValid || validation.User == null)
            return Result<AuthResponse>.Failure(validation.Error ?? "Telegram sign-in could not be verified.");

        var telegramUser = validation.User;
        var user = await _context.Users.FirstOrDefaultAsync(u => u.TelegramUserId == telegramUser.Id);

        if (user == null)
        {
            user = BuildNewCustomer(telegramUser);
            _context.Users.Add(user);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two first-time requests raced; the unique index kept one. Use that account.
                _context.Users.Remove(user);
                user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.TelegramUserId == telegramUser.Id);
                if (user == null)
                    return Result<AuthResponse>.Failure("Could not create your account. Please try again.");
            }
        }

        if (!user.IsActive)
            return Result<AuthResponse>.Failure("Your account has been deactivated. Please contact support.");

        var token = _jwtTokenService.GenerateToken(user);
        return Result<AuthResponse>.Success(
            new AuthResponse { Token = token, User = MapToUserDto(user) },
            "Login successful");
    }

    private User BuildNewCustomer(TelegramWebAppUser telegramUser)
    {
        var avatar = telegramUser.PhotoUrl?.Trim();
        return new User
        {
            FullName = BuildFullName(telegramUser),
            Email = $"tg{telegramUser.Id}@{PlaceholderEmailDomain}",
            // Nobody knows this password, so the account can only be reached through Telegram.
            PasswordHash = _passwordHasher.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            Role = "Customer",
            IsActive = true,
            TelegramUserId = telegramUser.Id,
            AvatarUrl = avatar != null && avatar.Length <= 500 && avatar.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? avatar
                : null,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static string BuildFullName(TelegramWebAppUser telegramUser)
    {
        var candidates = new[]
        {
            $"{telegramUser.FirstName} {telegramUser.LastName}".Trim(),
            telegramUser.Username?.Trim() ?? string.Empty
        };

        foreach (var candidate in candidates)
        {
            if (candidate.Length >= 2 && !InputSafety.ContainsDangerousMarkup(candidate))
                return candidate.Length > 100 ? candidate[..100] : candidate;
        }

        return "Telegram Customer";
    }

    private static UserDto MapToUserDto(User user) => new()
    {
        Id = user.Id,
        FullName = user.FullName,
        Email = user.Email,
        Role = user.Role,
        PhoneNumber = user.PhoneNumber,
        AvatarUrl = user.AvatarUrl
    };
}
