using TT_Website.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;

namespace TT_Website.Tests;

public class ContentPageServiceTests
{
    [Fact]
    public async Task PagesRespectVisibilityAndStayDeletedOnRestart()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var app = WebApplication.CreateBuilder();
        var seed = new SiteSeedService(db);
        await seed.SeedAsync(app.Environment, app.Configuration);
        var service = new ContentPageService(db, app.Environment);
        var parent = await service.CreateAsync("Spaß & Sport", null);
        Assert.Equal("spass-sport", parent.Slug);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync("Spaß & Sport", null));
        var child = await service.CreateAsync("Turniere", parent.Id);
        await service.SetActiveAsync(child.Id, true);
        Assert.Null(await service.GetBySlugAsync(child.Slug));
        await service.SetActiveAsync(parent.Id, true);
        Assert.NotNull(await service.GetBySlugAsync(child.Slug));
        var visible = (await service.GetNavigationAsync()).Single(x => x.Id == parent.Id);
        Assert.Equal(child.Id, Assert.Single(visible.Children).Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(parent.Id));
        await service.DeleteAsync(child.Id);
        await service.DeleteAsync(parent.Id);
        var training = (await service.GetBySlugAsync("training"))!;
        await service.SetActiveAsync(training.Id, false);
        var seeded = (await service.GetBySlugAsync("leitbild"))!;
        await service.DeleteAsync(seeded.Id);
        db.ChangeTracker.Clear();
        await seed.SeedAsync(app.Environment, app.Configuration);
        Assert.Null(await service.GetBySlugAsync("training"));
        Assert.Null(await service.GetByIdAsync(seeded.Id));
        Assert.Null(await service.GetByIdAsync(parent.Id));
    }

    [Theory]
    [InlineData(" Über Uns ", "ueber-uns")]
    [InlineData("Tischtennis TV", "tischtennis-tv")]
    [InlineData("Spaß & Sport", "spass-&-sport")]
    public void NormalizeSlug_ReturnsStableRoute(string input, string expected)
    {
        Assert.Equal(expected, ContentPageService.NormalizeSlug(input));
    }

    [Theory]
    [InlineData("single", "single")]
    [InlineData("image-left", "image-left")]
    [InlineData("unknown", "cards")]
    [InlineData(null, "cards")]
    public void NormalizeLayoutStyle_UsesKnownValuesOrFallback(string? input, string expected)
    {
        Assert.Equal(expected, ContentPageService.NormalizeLayoutStyle(input));
    }
}
