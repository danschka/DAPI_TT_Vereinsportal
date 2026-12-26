using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TT_Website.Data;

namespace TT_Website.Tests;

public class DatabaseMigrationTests
{
    [Fact]
    public async Task UnifiedLoginPreservesPortalSettingsAndImportHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.GetService<IMigrator>().MigrateAsync("20261224141549_PortalWorkflows");
        await context.Database.ExecuteSqlRawAsync("""
            INSERT INTO InstagramConnections
              (Id,Account,Username,Token,Automatic,Minutes,Images,Albums,Reels,Hashtags,Link,RetentionDays,Failures,Revision)
            VALUES (1,'99','verein','legacy',0,45,1,1,0,1,1,90,0,2);
            """);
        context.InstagramImports.Add(new() { Account="99", MediaId="123" });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        await context.Database.MigrateAsync();
        var saved=await context.InstagramConnections.SingleAsync();
        Assert.Equal("legacy",saved.Token);
        Assert.Equal(45,saved.Minutes);
        Assert.False(saved.Automatic);
        Assert.Null(saved.BusinessId);
        Assert.Null(saved.ProtectedAppSecret);
        Assert.Equal("123",(await context.InstagramImports.SingleAsync()).MediaId);
    }

    [Fact]
    public async Task AllMigrations_ApplyToEmptyDatabase()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var context = new AppDbContext(options);

        await context.Database.MigrateAsync();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.False(await context.CalendarEvents.AnyAsync());
    }
}
