using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class PageTableTests
{
    [Fact]
    public async Task TableCanBeEditedInPlaceAndRemovedOnlyAfterItsLastReference()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var tables = new PageTableService(db);
        var pages = new ContentPageService(db, WebApplication.CreateBuilder().Environment);
        var data = new PageTable { Name = "Sieger", Rows = PageTable.FromClipboard("Jahr\tName\r\n2024\tA\r\n2025\r\n") };
        Assert.Equal(["2025", ""], data.Rows.Last());
        var id = await tables.SaveAsync(null, data);
        var blocks = new CmsContentBlock[] { new(null, "Text"), new(null, "", TableId: id), new(null, "", "/bild.png") };
        var content = CmsContentParser.Serialize(blocks);
        Assert.Equal(blocks, CmsContentParser.Parse(content));
        var page = await pages.CreateAsync("Testseite", null);
        var edit = (await pages.GetByIdAsync(page.Id))!;
        edit.Content = content;
        await pages.UpdateContentAsync(edit, true);
        data.Rows[2][1] = "B";
        await tables.SaveAsync(id, data);
        var saved = await pages.GetBySlugAsync(page.Slug);
        var referencedId = CmsContentParser.Parse(saved!.Content)[1].TableId!.Value;
        Assert.Equal("B", (await tables.LoadAsync([referencedId]))[id].Rows[2][1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => tables.DeleteAsync(id));
        edit.Content = "Nur Text";
        await pages.UpdateContentAsync(edit);
        await tables.DeleteAsync(id);
        Assert.Empty(await tables.LoadAsync());
        edit.Content = content;
        await Assert.ThrowsAsync<InvalidOperationException>(() => pages.UpdateContentAsync(edit));
    }

    [Fact]
    public async Task ActionCardsUseActiveChildrenAndOnlyPublicGalleryImages()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var parent = new ContentPage { Slug = "aktionen" };
        var child = new ContentPage { Slug = "camp", Parent = parent, Title = "Camp" };
        var group = new GalleryGroup { IsPublic = false, Images = [new() { GalleryImage = new() { ImagePath = "/test.png" } }] };
        child.GalleryGroups.Add(new() { GalleryGroup = group });
        db.ContentPages.AddRange(child, new ContentPage { Slug = "draft", Parent = parent, IsActive = false });
        await db.SaveChangesAsync();
        var app = WebApplication.CreateBuilder();
        var path = Directory.CreateTempSubdirectory();
        try
        {
            app.Environment.WebRootPath = path.FullName;
            app.Environment.WebRootFileProvider = new Microsoft.Extensions.FileProviders.NullFileProvider();
            await File.WriteAllBytesAsync(Path.Combine(path.FullName, "test.png"), [1]);
            var pages = new ContentPageService(db, app.Environment);
            var card = Assert.Single(await pages.GetActionCardsAsync(parent.Id));
            Assert.Equal("/seite/camp", card.Url);
            Assert.Null(card.Cover);
            group.IsPublic = true;
            await db.SaveChangesAsync();
            Assert.Equal("/test.png", Assert.Single(await pages.GetActionCardsAsync(parent.Id)).Cover);
        }
        finally { path.Delete(true); }
    }
}
