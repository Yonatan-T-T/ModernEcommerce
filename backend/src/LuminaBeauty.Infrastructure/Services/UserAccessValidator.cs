using LuminaBeauty.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LuminaBeauty.Infrastructure.Services;

/// <summary>
/// JWTs stay valid for up to 24 hours. This check makes a token stop working when its user
/// has been deactivated, deleted, or given a different role since the token was issued.
/// Results are cached briefly so the database isn't hit on every request.
/// </summary>
public class UserAccessValidator
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    private readonly IApplicationDbContext _context;
    private readonly IMemoryCache _cache;

    public UserAccessValidator(IApplicationDbContext context, IMemoryCache cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<bool> IsTokenStillValidAsync(int userId, string? tokenRole)
    {
        var key = $"user_access:{userId}";
        if (!_cache.TryGetValue(key, out (bool IsActive, string Role)? current))
        {
            var row = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, u.Role })
                .FirstOrDefaultAsync();
            current = row == null ? null : (row.IsActive, row.Role);
            _cache.Set(key, current, CacheDuration);
        }

        return current is { IsActive: true } c && string.Equals(c.Role, tokenRole, StringComparison.Ordinal);
    }
}
