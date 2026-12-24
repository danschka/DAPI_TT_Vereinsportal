using Bunit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TT_Website.Components.Shared;
using TT_Website.Data;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class TableTennisTvTests : BunitContext
{
    private readonly SqliteConnection connection;
    private readonly AppDbContext database;
    private readonly TableTennisTvService tv;

    public TableTennisTvTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        database.Database.EnsureCreated();
        tv = new TableTennisTvService(new SiteSettingsService(database));
        Services.AddSingleton(tv);
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.Setup<bool>("portalConsent.allowPlayer").SetResult(true);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?t=20", "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ", "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.twitch.tv/tt_bogen", "https://player.twitch.tv/?channel=tt_bogen&parent=www.example.org")]
    [InlineData("https://www.twitch.tv/videos/123456", "https://player.twitch.tv/?video=v123456&parent=www.example.org")]
    public void PlatformLinksBecomeTrustedEmbeds(string input, string expected)
    {
        Assert.StartsWith(expected, TableTennisTvService.GetPlatformEmbed(input, "www.example.org"));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://youtube.com.attacker.org/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com@attacker.org/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://user:password@youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com/watch?v=invalid")]
    [InlineData("https://www.youtube.com/@channel/live")]
    [InlineData("https://twitch.tv/directory")]
    public void InvalidPlatformLinksAreRejected(string input) => Assert.Null(TableTennisTvService.GetPlatformEmbed(input, "example.org"));

    [Theory]
    [InlineData("rtsp://camera.local/live")]
    [InlineData("http://camera.local/live.m3u8")]
    [InlineData("https://admin:password@camera.local/live.m3u8")]
    public async Task InvalidCameraSettingsCannotBeSaved(string input)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => tv.SaveAsync(new() { CameraUrl = input }));
        Assert.Empty(database.SiteSettings);
    }

    [Fact]
    public async Task BothSourcesAndDefaultPersistTogether()
    {
        await tv.SaveAsync(new() { PlatformUrl = " https://twitch.tv/tt_bogen ", CameraUrl = "https://camera.example.org/live", CameraFormat = "embed", DefaultSource = "camera" });
        var loaded = await tv.GetAsync();
        Assert.Equal("https://twitch.tv/tt_bogen", loaded.PlatformUrl);
        Assert.Equal("https://camera.example.org/live", loaded.CameraUrl);
        Assert.Equal("embed", loaded.CameraFormat);
        Assert.Equal("camera", loaded.DefaultSource);
        Assert.Single(database.SiteSettings);
    }

    [Fact]
    public async Task SwitchingSourcesUnloadsPlayerAndRequiresLoadingNewSource()
    {
        await tv.SaveAsync(new() { PlatformUrl = "https://youtu.be/dQw4w9WgXcQ", CameraUrl = "https://camera.example.org/player", CameraFormat = "embed" });
        var component = Render<TableTennisTv>();
        Assert.Empty(component.FindAll("iframe"));
        component.FindAll("button").Single(x => x.TextContent == "Player laden").Click();
        Assert.Contains("youtube-nocookie.com", component.Find("iframe").GetAttribute("src"));
        component.FindAll("button").Single(x => x.TextContent == "Hallenkamera").Click();
        Assert.Empty(component.FindAll("iframe"));
        component.FindAll("button").Single(x => x.TextContent == "Player laden").Click();
        Assert.Equal("https://camera.example.org/player", component.Find("iframe").GetAttribute("src"));
        component.FindAll("button").Single(x => x.TextContent == "Player schließen").Click();
        Assert.Empty(component.FindAll("iframe"));
    }

    [Fact]
    public async Task CameraDefaultUsesVideoAndInitializesHlsOnlyAfterConsent()
    {
        await tv.SaveAsync(new() { CameraUrl = "https://camera.example.org/live.m3u8", DefaultSource = "camera" });
        var component = Render<TableTennisTv>();
        Assert.Empty(component.FindAll("video"));
        component.FindAll("button").Single(x => x.TextContent == "Player laden").Click();
        Assert.Single(component.FindAll("video"));
        Assert.Empty(component.FindAll("iframe"));
        Assert.Contains(JSInterop.Invocations, x => x.Identifier == "import");
    }

    [Fact]
    public void EmptySourcesShowHelpfulStateWithoutExternalConnection()
    {
        var component = Render<TableTennisTv>();
        Assert.Contains("kein Stream eingerichtet", component.Markup);
        Assert.Empty(component.FindAll("iframe,video"));
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public void AdminFormSavesSourcesAndSelectedDefault()
    {
        var component = Render<TableTennisTvSettingsForm>();
        component.Find("#tv-platform").Change("https://twitch.tv/tt_bogen");
        component.Find("#tv-camera").Change("https://camera.example.org/live.m3u8");
        component.Find("#tv-default").Change("camera");
        component.Find("button").Click();
        component.WaitForAssertion(() => Assert.Contains("TV-Einstellungen gespeichert", component.Markup));
        var saved = System.Text.Json.JsonSerializer.Deserialize<TableTennisTvSettings>(Assert.Single(database.SiteSettings).Value)!;
        Assert.Equal("https://twitch.tv/tt_bogen", saved.PlatformUrl);
        Assert.Equal("camera", saved.DefaultSource);
    }

    [Fact]
    public void AdminFormShowsInvalidLinkAndKeepsStoredSettings()
    {
        var component = Render<TableTennisTvSettingsForm>();
        component.Find("#tv-camera").Change("rtsp://camera.local/live");
        component.Find("button").Click();
        component.WaitForAssertion(() => Assert.Contains("HTTPS-Adresse", component.Find("[role=status]").TextContent));
        Assert.Empty(database.SiteSettings);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { database.Dispose(); connection.Dispose(); }
    }
}
