using LuminaBeauty.Infrastructure.Persistence;
using LuminaBeauty.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.Application.Tests;

public class DbInitializerTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private bool IndexExists(string name)
    {
        using var ctx = _db.CreateContext();
        return ctx.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'index' AND name = {0}", name)
            .AsEnumerable()
            .Single() > 0;
    }

    [Fact]
    public async Task Seed_AddsClientRequestIdUniqueIndex_ToLegacyDatabase()
    {
        using (var ctx = _db.CreateContext())
            ctx.Database.ExecuteSqlRaw("DROP INDEX \"IX_Orders_ClientRequestId\";");
        Assert.False(IndexExists("IX_Orders_ClientRequestId"));

        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher());

        Assert.True(IndexExists("IX_Orders_ClientRequestId"));
    }

    public static readonly string[] QueryIndexes =
    {
        "IX_Orders_CreatedAt", "IX_Orders_Status", "IX_Orders_SalesChannel_CreatedAt", "IX_Orders_CustomerEmail",
        "IX_InventoryTransactions_ProductId_CreatedAt", "IX_Reviews_ProductId_IsApproved",
        "IX_StockVerifications_Status_SubmittedAt"
    };

    [Fact]
    public void NewDatabase_HasQueryIndexes()
    {
        Assert.All(QueryIndexes, name => Assert.True(IndexExists(name), name));
    }

    [Fact]
    public async Task Seed_AddsQueryIndexes_ToLegacyDatabase()
    {
        using (var ctx = _db.CreateContext())
            foreach (var name in QueryIndexes)
            {
                var sql = $"DROP INDEX IF EXISTS \"{name}\";"; // fixed test constants
                ctx.Database.ExecuteSqlRaw(sql);
            }

        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher(), options: new DbSeedOptions { SeedDemoData = false });

        Assert.All(QueryIndexes, name => Assert.True(IndexExists(name), name));
    }

    [Fact]
    public async Task Seed_WithDuplicateLegacyKeys_DoesNotFailStartup()
    {
        using (var ctx = _db.CreateContext())
        {
            ctx.Database.ExecuteSqlRaw("DROP INDEX \"IX_Orders_ClientRequestId\";");
            ctx.Orders.Add(new Domain.Entities.Order { OrderNumber = "LB-1", ClientRequestId = "same" });
            ctx.Orders.Add(new Domain.Entities.Order { OrderNumber = "LB-2", ClientRequestId = "same" });
            ctx.SaveChanges();
        }

        using (var ctx = _db.CreateContext())
            await DbInitializer.SeedAsync(ctx, new PasswordHasher());

        Assert.False(IndexExists("IX_Orders_ClientRequestId"));
        using var check = _db.CreateContext();
        Assert.Equal(2, check.Orders.Count(o => o.ClientRequestId == "same")); // no data touched
    }
}
