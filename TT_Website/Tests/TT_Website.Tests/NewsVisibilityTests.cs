using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class NewsVisibilityTests
{
    [Fact]
    public async Task PublicDetailsRejectDraftWhileAdminCanEditIt()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await database.Database.EnsureCreatedAsync();
        var draft = new NewsPost { Title = "Draft", IsPublished = false };
        var published = new NewsPost { Title = "Published", IsPublished = true };
        database.NewsPosts.AddRange(draft, published);
        await database.SaveChangesAsync();
        var service = new NewsService(database, new TestWebHostEnvironment());
        Assert.Null(await service.GetPublishedByIdAsync(draft.Id));
        Assert.NotNull(await service.GetPublishedByIdAsync(published.Id));
        Assert.NotNull(await service.GetByIdAsync(draft.Id));
    }
}
