using System.Net;
using System.Text.Json;
using Bunit;
using TT_Website.Components.Shared;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class TeamScheduleTests
{
    [Fact]
    public void CompletedUpcomingAndPostponedMatchesArePreserved()
    {
        var rows = TeamScheduleRows.Normalize([
            ["Datum", "Zeit", "Halle", "Heimmannschaft", "Gastmannschaft", "Spiele", "Sätze"],
            ["10.10.2026", "19:30 Uhr", "1", "Bogen", "Gast A", "6:4", "20:15"],
            ["24.10.2026", "19:00", "2", "Gast B", "Bogen"],
            ["31.10.2026", "18:00", "1", "Bogen", "Gast C", "verlegt"],
            ["07.11.2026", "18:00", "1", "Bogen", "Gast D", "-"],
            ["Hinweis", "Keine Begegnungen an Feiertagen"]
        ]);

        Assert.Equal(5, rows.Count);
        Assert.Equal(new[] { "10.10.2026", "19:30", "Bogen", "Gast A", "6:4" }, rows[1]);
        Assert.Equal(new[] { "24.10.2026", "19:00", "Gast B", "Bogen", "Ausstehend" }, rows[2]);
        Assert.Equal("verlegt", rows[3][4]);
        Assert.Equal("-", rows[4][4]);
    }

    [Fact]
    public void TeamColumnsAreIndependentOfResultAndTimePositions()
    {
        var rows = TeamScheduleRows.Normalize([
            ["Datum", "Zeit", "Heim", "Gast", "Ergebnis"],
            ["24.10.2026", "19:00", "Bogen", "Gast"]
        ]);
        Assert.Equal("Bogen", rows[1][2]);
        Assert.Equal("Gast", rows[1][3]);
        Assert.Equal("Ausstehend", rows[1][4]);
    }

    [Fact]
    public void MissingResultColumnDoesNotMistakeTimeForScore()
    {
        var rows = TeamScheduleRows.Normalize([
            ["Datum", "Zeit", "Heim", "Gast"],
            ["24.10.2026", "19:00", "Bogen", "Gast"]
        ]);
        Assert.Equal("Ausstehend", rows[1][4]);
    }

    [Fact]
    public async Task ImportAndRenderedTableIncludeFixturesWithEmptyResultCells()
    {
        using var client = new HttpClient(new FixtureHandler());
        var import = new MyTischtennisImportService(client);
        var result = await import.ImportAsync("https://www.mytischtennis.de/test/spielplan/gesamt");
        var rows = JsonSerializer.Deserialize<List<List<string>>>(result.ScheduleDataJson)!;
        Assert.Equal(4, rows.Count);
        Assert.Equal("Ausstehend", rows[2][4]);
        Assert.Equal("verlegt", rows[3][4]);

        using var context = new BunitContext();
        var table = context.Render<DataTableCard>(parameters => parameters.Add(p => p.Rows, rows));
        Assert.Equal(3, table.FindAll("tbody tr").Count);
        Assert.Contains("Gast B", table.Markup);
        Assert.Contains("Ausstehend", table.Markup);
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    <html><body><table>
                    <tr><th>Datum</th><th>Zeit</th><th>Halle</th><th>Heimmannschaft</th><th>Gastmannschaft</th><th>Spiele</th></tr>
                    <tr><td>10.10.2026</td><td>19:30</td><td>1</td><td>Bogen</td><td>Gast A</td><td>6:4</td></tr>
                    <tr><td>24.10.2026</td><td>19:00</td><td>1</td><td>Bogen</td><td>Gast B</td><td></td></tr>
                    <tr><td>31.10.2026</td><td>19:00</td><td>1</td><td>Bogen</td><td>Gast C</td><td>verlegt</td></tr>
                    </table></body></html>
                    """)
            });
    }
}
