using System.ComponentModel.DataAnnotations;

namespace LuminaBeauty.Application.DTOs.Auth;

public class LoginRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class RegisterRequest
{
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;
    [MaxLength(150)]
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    [MaxLength(30)]
    public string? PhoneNumber { get; set; }
}

public class TelegramLoginRequest
{
    /// <summary>The raw <c>Telegram.WebApp.initData</c> string, exactly as Telegram passed it to the Mini App.</summary>
    [MaxLength(8192)]
    public string InitData { get; set; } = string.Empty;
}

public class AuthResponse
{
    public string Token { get; set; } = string.Empty;
    public UserDto User { get; set; } = null!;
}

public class UserDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = "Customer";
    public string? PhoneNumber { get; set; }
    public string? AvatarUrl { get; set; }
}

public class UpdateProfileRequest
{
    [MaxLength(100)]
    public string FullName { get; set; } = string.Empty;
    [MaxLength(30)]
    public string? PhoneNumber { get; set; }
    public string? AvatarUrl { get; set; }
}

public class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
