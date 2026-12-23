using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class ChairContactTests
{
    [Fact]
    public async Task ChairIsSavedWithContactPageAndCanBeClearedIndependentlyOfClubEmail()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var settings = new SiteSettingsService(db);
        await settings.SetValueAsync(SiteSettingsService.MemberApplicationRecipientEmail, "verein@example.org");
        var pages = new ContentPageService(db, WebApplication.CreateBuilder().Environment);
        var contact = await pages.CreateAsync("Kontakt", null);
        var other = await pages.CreateAsync("Training", null);
        var edit = (await pages.GetByIdAsync(contact.Id))!;
        var chair = new ChairContact { Name = " Max Muster ", Email = "vorsitz@example.org", Address = "Weg 1\n12345 Ort" };
        Assert.False((await pages.GetChairContactAsync()).HasDetails);
        await pages.UpdateContentAsync(other, chair: chair);
        Assert.False((await pages.GetChairContactAsync()).HasDetails);
        await pages.UpdateContentAsync(edit, true, chair);
        db.ChangeTracker.Clear();
        Assert.Equal(chair with { Name = "Max Muster" }, await pages.GetChairContactAsync());
        edit.Title = "Änderung";
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pages.UpdateContentAsync(edit, chair: chair with { Email = "ungültig" }));
        Assert.Equal("Kontakt", (await pages.GetByIdAsync(contact.Id))!.Title);
        Assert.Equal(chair.Email, (await pages.GetChairContactAsync()).Email);
        await pages.UpdateContentAsync(edit, chair: new ChairContact { Name = " " });
        Assert.False((await pages.GetChairContactAsync()).HasDetails);
        await pages.UpdateContentAsync(edit, chair: chair);
        await pages.DeleteAsync(contact.Id);
        Assert.False((await pages.GetChairContactAsync()).HasDetails);
        Assert.Equal("verein@example.org", await settings.GetValueAsync(SiteSettingsService.MemberApplicationRecipientEmail));
    }

    [Theory]
    [InlineData("+49 (0) 123 456-7", "tel:+491234567")]
    [InlineData("0123 / 456 78", "tel:012345678")]
    [InlineData("", null)]
    [InlineData("0123?x=1", null)]
    public void PhoneLinksKeepOnlyDialableCharacters(string phone, string? expected)
    {
        var contact = new ChairContact { Phone = phone };
        Assert.Equal(expected, contact.PhoneLink);
        if (expected is null && phone.Length > 0) Assert.Throws<InvalidOperationException>(() => contact.Normalized());
    }

    [Fact]
    public void EmailLinksEncodeSpecialCharactersAndRejectExtraRecipients()
    {
        Assert.Equal("mailto:tt%2Bkontakt@example.org", new ChairContact { Email = "tt+kontakt@example.org" }.EmailLink);
        Assert.Null(new ChairContact { Email = "a@example.org\r\nBcc: b@example.org" }.EmailLink);
    }
}
