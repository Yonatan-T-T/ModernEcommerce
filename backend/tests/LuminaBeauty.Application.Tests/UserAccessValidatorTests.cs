using LuminaBeauty.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LuminaBeauty.Application.Tests;

public class UserAccessValidatorTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private async Task<bool> IsAllowedAsync(int userId, string tokenRole)
    {
        using var ctx = _db.CreateContext();
        var validator = new UserAccessValidator(ctx, new MemoryCache(new MemoryCacheOptions()));
        return await validator.IsTokenStillValidAsync(userId, tokenRole);
    }

    [Fact]
    public async Task ActiveUser_WithSameRole_IsAllowed()
    {
        var id = _db.SeedUser("a@example.com", role: "Admin");
        Assert.True(await IsAllowedAsync(id, "Admin"));
    }

    [Fact]
    public async Task DeactivatedUser_IsRejected()
    {
        var id = _db.SeedUser("b@example.com", role: "Customer");
        using (var ctx = _db.CreateContext())
            ctx.Users.Where(u => u.Id == id).ExecuteUpdate(s => s.SetProperty(u => u.IsActive, false));

        Assert.False(await IsAllowedAsync(id, "Customer"));
    }

    [Fact]
    public async Task UserWhoseRoleChanged_IsRejected()
    {
        var id = _db.SeedUser("c@example.com", role: "Customer");
        Assert.False(await IsAllowedAsync(id, "Admin")); // token issued while they were Admin
    }

    [Fact]
    public async Task DeletedUser_IsRejected()
    {
        Assert.False(await IsAllowedAsync(999, "Customer"));
    }
}
