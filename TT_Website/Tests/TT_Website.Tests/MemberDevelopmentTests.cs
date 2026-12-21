using Bunit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TT_Website.Components.Shared;
using TT_Website.Data;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class MemberDevelopmentTests
{
    [Fact]
    public async Task ChartRendersStoredDatesAndValuesInHtmlTooltips()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await database.Database.EnsureCreatedAsync();
        var settings = new SiteSettingsService(database);
        await settings.SetMemberDevelopmentAsync([
            new(new DateTime(2020, 1, 1), 100), new(new DateTime(2024, 1, 1), 160)
        ]);
        using var render = new BunitContext();
        render.Services.AddSingleton(settings);
        var component = render.Render<MemberDevelopmentChart>();
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("button.member-chart-point").Count));
        Assert.Contains("160 Mitglieder", component.FindAll(".member-chart-tooltip")[1].TextContent);
        Assert.Equal("01.01.2024: 160 Mitglieder", component.FindAll("button.member-chart-point")[1].GetAttribute("aria-label"));
        Assert.Empty(component.FindAll("svg .member-chart-tooltip"));
        Assert.Empty(component.FindAll("svg text"));
        Assert.Equal(["0", "50", "100", "150", "200"],
            component.FindAll(".member-chart-value").Select(label => label.TextContent));
        Assert.Equal("92", component.FindAll("circle.member-line-chart__point")[1].GetAttribute("cy"));
        Assert.Equal(new[] { "2020", "2024" }, component.FindAll(".member-chart-date").Select(label => label.TextContent.Trim()));
    }

    [Fact]
    public async Task MalformedHistoricalEntriesDoNotBreakPublicPages()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await database.Database.EnsureCreatedAsync();
        var settings = new SiteSettingsService(database);
        await settings.SetValueAsync(SiteSettingsService.MemberDevelopmentData,
            """[null,5,"invalid",{"year":10000,"value":1},{"year":0,"value":2},{"year":2024,"value":160}]""");
        var entries = await settings.GetMemberDevelopmentAsync();
        Assert.Single(entries);
        Assert.Equal(new MemberDevelopmentEntry(new DateTime(2024, 1, 1), 160), entries[0]);
    }
}
