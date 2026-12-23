using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class PageComponentTests
{
    [Fact]
    public void TextAndPositionSurviveForAllComponents()
    {
        CmsContentBlock[] blocks =
        [
            new("Bild", "Absatz", "/uploads/pages/a.png", "left", 40, TextWithImage: true),
            new("Karte", "Begleittext", "/uploads/pages/b.jpg", "right", 35, ImageCaption: "Camp", CardUrl: "/seite/camp"),
            new("Tabelle", "Rangliste", ImagePlacement: "below", ImageWidth: 75, TableId: 7),
            new(null, "", "/uploads/pages/c.jpg", ImageCaption: "Kontakt", CardUrl: "/kontakt")
        ];
        var saved = CmsContentParser.Parse(CmsContentParser.Serialize(blocks));
        Assert.Equal(blocks, saved);
        Assert.False(saved[1].IsImage);
        Assert.False(saved[1].StandaloneCard);
        Assert.True(saved[3].StandaloneCard);
    }

    [Fact]
    public void ActionOverridesFollowPageVisibilityAndDoNotPersistGalleryDefaults()
    {
        var children = new Dictionary<int, ActionCard>
        {
            [1] = new("camp", "Camp", "/seite/camp", "/uploads/gallery/public.jpg", 1, true),
            [2] = new("draft", "Entwurf", "/seite/draft", null, 2, false),
            [3] = new("hidden", "Versteckt", "/seite/hidden", null, 3, true)
        };
        CmsContentBlock[] blocks =
        [
            new(null, "", ActionPageId: 3, CardHidden: true),
            new(null, "", "/uploads/pages/cover.png", ImageCaption: "Mein Camp", ActionPageId: 1),
            new(null, "", ActionPageId: 99)
        ];
        var stored = CmsContentParser.Serialize(ActionCard.IncludeChildren(blocks, children));
        Assert.DoesNotContain("public.jpg", stored);
        var parsed = CmsContentParser.Parse(stored);
        Assert.Equal(3, parsed.Count);
        var shown = Assert.Single(ActionCard.ForDisplay(parsed, children));
        Assert.Equal("/uploads/pages/cover.png", shown.ImagePath);
        Assert.Equal("/seite/camp", shown.CardUrl);
        Assert.Equal("Mein Camp", shown.ImageCaption);
        children[1] = children[1] with { IsActive = false };
        children[2] = children[2] with { IsActive = true, Title = "Turnier" };
        Assert.Equal("Turnier", Assert.Single(ActionCard.ForDisplay(parsed, children)).ImageCaption);
        children[4] = new("neu", "Neu", "/seite/neu", null, 4, true);
        Assert.Equal(2, ActionCard.ForDisplay(parsed, children).Count());
    }

    [Theory]
    [InlineData("/kontakt", "/kontakt")]
    [InlineData("/seite/camp?jahr=2027#anmeldung", "/seite/camp?jahr=2027#anmeldung")]
    [InlineData(" https://example.org/ ", "https://example.org/")]
    [InlineData("//example.org", null)]
    [InlineData("/\\example.org", null)]
    [InlineData("/\t/example.org", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("https://user@example.org", null)]
    public void CardLinksOnlyAllowSitePathsOrWebAddresses(string link, string? expected) =>
        Assert.Equal(expected, SafeUrls.CardLinkOrNull(link));

    [Fact]
    public async Task IncompleteCardsCannotReplaceSavedPage()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var pages = new ContentPageService(db, WebApplication.CreateBuilder().Environment);
        var page = await pages.CreateAsync("Camp", null);
        var edit = (await pages.GetByIdAsync(page.Id))!;
        foreach (var card in new CmsContentBlock[]
        {
            new(null, "", CardUrl: "/kontakt"),
            new(null, "", ImageCaption: "Kontakt", CardUrl: "javascript:alert(1)"),
            new(null, "", ImageCaption: "Kontakt", CardUrl: "/kontakt")
        })
        {
            edit.Content = CmsContentParser.Serialize([card]);
            await Assert.ThrowsAsync<InvalidOperationException>(() => pages.UpdateContentAsync(edit, true));
        }
        Assert.Null(await pages.GetBySlugAsync("camp"));
    }
}
