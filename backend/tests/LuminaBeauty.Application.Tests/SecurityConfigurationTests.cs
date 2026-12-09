using System.Text;
using LuminaBeauty.Domain.Entities;
using LuminaBeauty.Infrastructure.Persistence;
using LuminaBeauty.Infrastructure.Services;
using Microsoft.Extensions.Configuration;

namespace LuminaBeauty.Application.Tests;

public class JwtSecretTests
{
    private const string LeakedKey = "LuminaBeautyUltraSecretLuxuryCosmeticsKey2026!#ExpertEditionVeryLongAndSecureKey";
    private const string StrongKey = "f3a9c1d27e8b46f0a5d9e2c7b1f84a36d0e5c9b2a7f14e68c3d0b9a2e5f71c48";

    [Fact]
    public void Production_WithoutSecret_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JwtSecret.Resolve(null, isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => JwtSecret.Resolve("", isDevelopment: false));
    }

    [Fact]
    public void Production_WithShortSecret_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JwtSecret.Resolve("too-short", isDevelopment: false));
    }

    [Fact]
    public void Production_WithPreviouslyCommittedSecret_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JwtSecret.Resolve(LeakedKey, isDevelopment: false));
    }

    [Fact]
    public void Production_WithStrongSecret_ReturnsIt()
    {
        Assert.Equal(StrongKey, JwtSecret.Resolve(StrongKey, isDevelopment: false));
    }

    [Fact]
    public void Development_WithoutSecret_GeneratesRandomStrongKeyPerCall()
    {
        var a = JwtSecret.Resolve(null, isDevelopment: true);
        var b = JwtSecret.Resolve(null, isDevelopment: true);

        Assert.True(Encoding.UTF8.GetByteCount(a) >= JwtSecret.MinimumBytes);
        Assert.NotEqual(a, b);
        Assert.NotEqual(LeakedKey, a);
    }

    [Fact]
    public void Development_WithConfiguredSecret_UsesIt()
    {
        Assert.Equal(StrongKey, JwtSecret.Resolve(StrongKey, isDevelopment: true));
    }

    [Fact]
    public void JwtTokenService_WithoutConfiguredSecret_Throws()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var service = new JwtTokenService(config);

        Assert.Throws<InvalidOperationException>(() =>
            service.GenerateToken(new User { Id = 1, FullName = "A", Email = "a@example.com", Role = "Admin" }));
    }
}

public class DemoSeedTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SeedDemoDataDisabled_CreatesNoUsersOrCatalog()
    {
        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: new DbSeedOptions { SeedDemoData = false });

        using var check = _db.CreateContext();
        Assert.Empty(check.Users);
        Assert.Empty(check.Products);
    }

    [Fact]
    public async Task SeedDemoDataDisabled_WithBootstrapAdmin_CreatesOnlyThatAdmin()
    {
        var hasher = new PasswordHasher();
        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, hasher, options: new DbSeedOptions
            {
                SeedDemoData = false,
                BootstrapAdminEmail = "Owner@Example.com",
                BootstrapAdminPassword = "Sup3r-Strong-Passw0rd"
            });

        using var check = _db.CreateContext();
        var admin = Assert.Single(check.Users);
        Assert.Equal("owner@example.com", admin.Email);
        Assert.Equal("Admin", admin.Role);
        Assert.True(hasher.VerifyPassword("Sup3r-Strong-Passw0rd", admin.PasswordHash));
    }

    [Fact]
    public async Task SeedDemoDataDisabled_DoesNotCreateSecondAdminOnRestart()
    {
        var options = new DbSeedOptions
        {
            SeedDemoData = false,
            BootstrapAdminEmail = "owner@example.com",
            BootstrapAdminPassword = "Sup3r-Strong-Passw0rd"
        };
        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: options);
        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: options with { BootstrapAdminEmail = "other@example.com" });

        using var check = _db.CreateContext();
        Assert.Single(check.Users);
    }

    [Fact]
    public async Task SeedDemoDataDisabled_DoesNotAddDemoSalesUserToExistingDatabase()
    {
        _db.SeedUser("someone@example.com", role: "Admin");

        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: new DbSeedOptions { SeedDemoData = false });

        using var check = _db.CreateContext();
        Assert.DoesNotContain(check.Users, u => u.Email == "sales@luminabeauty.com");
    }

    [Fact]
    public async Task SeedDemoDataEnabled_SeedsDemoAccounts()
    {
        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: new DbSeedOptions { SeedDemoData = true });

        using var check = _db.CreateContext();
        Assert.Contains(check.Users, u => u.Email == "admin@luminabeauty.com");
        Assert.NotEmpty(check.Products);
    }
}
