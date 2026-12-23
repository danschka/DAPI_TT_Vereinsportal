using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class PageChartTests
{
    [Theory]
    [InlineData("Gruppe\tWert\r\nJugend\t12,5\r\nErwachsene\t25")]
    [InlineData("Jugend;12,5\nErwachsene;25")]
    [InlineData("Jugend,12.5\nErwachsene,25")]
    public void CanPasteLabelsAndNumbersWithOrWithoutHeaders(string input)
    {
        var source = new PageTable { ChartType = ChartKind.Pie, Rows = ChartData.FromClipboard(input) };
        var chart = ChartData.Create(source);
        Assert.Equal([new ChartPoint("Jugend", 12.5m), new ChartPoint("Erwachsene", 25)], chart.Points);
    }

    [Fact]
    public void QuotedCsvKeepsCommasInsideLabelsAndNumbers()
    {
        var rows = ChartData.FromClipboard("\"Kinder, Jugend\",\"12,5\"\nErwachsene,30");
        var data = ChartData.Create(new PageTable { ChartType = ChartKind.Pie, Rows = rows });
        Assert.Equal(new ChartPoint("Kinder, Jugend", 12.5m), data.Points[0]);
    }

    [Fact]
    public void BarsAcceptNegativeValuesAndSkipBlankRows()
    {
        var source = new PageTable
        {
            ChartType = ChartKind.Bar, Rows = [["Jahr", "Saldo"], ["2024", "-1.234,56"], ["", ""], ["2025", "0"]]
        };
        var chart = ChartData.Create(source);
        Assert.Equal(-1234.56m, chart.Points[0].Value);
        Assert.Equal(2, chart.Points.Count);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("kein Wert")]
    [InlineData("")]
    public void RejectsInvalidPieData(string value)
    {
        var source = new PageTable
        {
            Name = "Anteile", ChartType = ChartKind.Pie, Rows = [["Gruppe", "Anzahl"], ["Jugend", value]]
        };
        Assert.Throws<InvalidDataException>(() => source.Validate());
    }

    [Fact]
    public async Task LegacyDataCanBeConvertedAndUpdatedWithoutChangingPageReference()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var service = new PageTableService(db);
        var id = await service.SaveAsync(null, new PageTable
        {
            Name = "Mitglieder", Rows = [["Nr", "Gruppe", "Anzahl"], ["1", "Jugend", "32"], ["2", "Erwachsene", "98"]]
        });
        var source = (await service.LoadAsync())[id];
        Assert.Null(source.ChartType);
        source.ChartType = ChartKind.Bar;
        source.LabelColumn = 1;
        source.ValueColumn = 2;
        Assert.Equal(id, await service.SaveAsync(id, source));
        var chart = ChartData.Create((await service.LoadAsync([id]))[id]);
        Assert.Equal(ChartKind.Bar, chart.Type);
        Assert.Equal("Anzahl", chart.Measure);
        Assert.Equal(new ChartPoint("Jugend", 32), chart.Points[0]);
        source.ChartType = ChartKind.Pie;
        Assert.Equal(id, await service.SaveAsync(id, source));
        Assert.Equal(ChartKind.Pie, ChartData.Create((await service.LoadAsync())[id]).Type);
    }
}
