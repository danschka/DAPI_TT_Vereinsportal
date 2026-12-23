using TT_Website.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using System.Security.Claims;
using TT_Website.Models;

namespace TT_Website.Tests;

public class ContentPageServiceTests
{
    [Fact]
    public async Task OnlyAuthenticatedAdminsSeeDraftsAndChildrenOfInactiveParents()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var service = new ContentPageService(db, WebApplication.CreateBuilder().Environment);
        var parent = await service.CreateAsync("Spielbetrieb", null);
        var child = await service.CreateAsync("Vereinsrangliste", parent.Id);
        await service.SetActiveAsync(child.Id, true);
        var member = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "cookie"));
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")]));
        var admin = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "cookie"));
        foreach (var viewer in new ClaimsPrincipal?[] { null, member, unauthenticated })
        {
            Assert.Empty(await service.GetNavigationAsync(viewer));
            Assert.Null(await service.GetBySlugAsync(parent.Slug, viewer));
            Assert.Null(await service.GetBySlugAsync(child.Slug, viewer));
        }
        var adminParent = Assert.Single(await service.GetNavigationAsync(admin));
        Assert.False(PageRoutes.IsPublic(adminParent));
        Assert.False(PageRoutes.IsPublic(Assert.Single(adminParent.Children)));
        Assert.True(CompetitionLinks.For(adminParent.Children, true).First().Inactive);
        Assert.NotNull(await service.GetBySlugAsync(parent.Slug, admin));
        Assert.False(PageRoutes.IsPublic((await service.GetBySlugAsync(child.Slug, admin))!));
        await service.SetActiveAsync(parent.Id, true);
        await service.SetActiveAsync(child.Id, false);
        Assert.Empty(Assert.Single(await service.GetNavigationAsync(member)).Children);
        Assert.Equal(child.Id, Assert.Single(Assert.Single(await service.GetNavigationAsync(admin)).Children).Id);
        Assert.Null(await service.GetBySlugAsync(child.Slug, member));
        Assert.NotNull(await service.GetBySlugAsync(child.Slug, admin));
    }

    [Fact]
    public async Task MenuReceivesChangesAfterSuccessfulPageWrites()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var changes = new PageNavigationChanges();
        var notifications = new List<bool?>();
        changes.Changed += () => notifications.Add(db.ContentPages.AsNoTracking().Select(p => (bool?)p.IsActive).SingleOrDefault());
        var service = new ContentPageService(db, WebApplication.CreateBuilder().Environment, changes);
        var draft = await service.CreateAsync("Turnier", null);
        await service.UpdateContentAsync(draft, publish: true);
        await service.SetActiveAsync(draft.Id, false);
        await service.SetActiveAsync(draft.Id, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync("Turnier", null));
        await service.DeleteAsync(draft.Id);
        Assert.Equal(new bool?[] { false, true, false, true, null }, notifications);
    }

    [Fact]
    public void AdminPreviewIncludesInactiveActionsWithoutRevealingManuallyHiddenCards()
    {
        var cards = new Dictionary<int, ActionCard>
        {
            [1] = new("fest", "Fest", "/seite/fest", null, 1, false),
            [2] = new("camp", "Camp", "/seite/camp", null, 2, true)
        };
        CmsContentBlock[] blocks = [new(null, "", ActionPageId: 2, CardHidden: true)];
        Assert.Empty(ActionCard.ForDisplay(blocks, cards));
        var draft = Assert.Single(ActionCard.ForDisplay(blocks, cards, includeDrafts: true));
        Assert.Equal(1, draft.ActionPageId);
        Assert.True(draft.Inactive);
    }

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
