using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public class CalendarEventServiceTests
{
    [Fact]
    public async Task IcsImportPublishesNamedEventsAndUpdatesOnlyTheSameCalendar()
    {
        await using var fixture = await CalendarFixture.CreateAsync();
        const string ics = """
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:game-1
            DTSTART:20260712T160000Z
            SUMMARY:Bogen – Straubing
            LOCATION:Halle 1
            END:VEVENT
            BEGIN:VEVENT
            UID:day
            DTSTART;VALUE=DATE:20260713
            SUMMARY:Turnier
            END:VEVENT
            END:VCALENDAR
            """;
        await fixture.Service.ImportAsync("Damen 1", ics);
        await fixture.Service.ImportAsync("Damen 2", ics);
        await fixture.Service.ImportAsync(" Damen 1 ", ics.Replace("160000Z", "170000Z"));
        var july = new DateTime(2026, 7, 12);
        var items = await fixture.Service.GetUpcomingAsync(july, july.AddDays(6));
        Assert.Equal(4, items.Count);
        Assert.Equal(july.AddHours(18), items[0].EventDate);
        Assert.Equal("Damen 1 · Bogen – Straubing", items[1].DisplayTitle);
        Assert.Equal(july.AddHours(19), items[1].EventDate);
        Assert.Equal("Halle 1", items[1].Description);
        var next = await fixture.Service.GetNextAsync(july.AddDays(1).AddHours(10));
        Assert.True(next!.IsAllDay);
    }

    [Fact]
    public async Task RecurringCalendarHonoursExceptionsAndRejectsIncompleteImports()
    {
        await using var fixture = await CalendarFixture.CreateAsync();
        const string ics = """
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:training
            DTSTART;TZID=Europe/Berlin:20260323T180000
            RRULE:FREQ=WEEKLY;COUNT=3
            EXDATE;TZID=Europe/Berlin:20260330T180000
            SUMMARY:Training
            END:VEVENT
            END:VCALENDAR
            """;
        await fixture.Service.ImportAsync("Jugend", ics);
        var items = await fixture.Service.GetAllAsync();
        Assert.Equal([new DateTime(2026, 3, 23, 18, 0, 0), new DateTime(2026, 4, 6, 18, 0, 0)],
            items.Select(item => item.EventDate));
        await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Service.ImportAsync("Kinder",
            ics.Replace("END:VCALENDAR", "BEGIN:VEVENT\nUID:bad\nSUMMARY:Ohne Datum\nEND:VEVENT\nEND:VCALENDAR")));
        Assert.Equal(2, await fixture.Context.CalendarEvents.CountAsync());
    }

    [Fact]
    public async Task GetUpcomingAsync_ReturnsOnlyEventsInsideFourteenDayWindow()
    {
        await using var fixture = await CalendarFixture.CreateAsync();
        var start = new DateTime(2026, 8, 7);
        fixture.Context.CalendarEvents.AddRange(
            Event("Heute", start.AddHours(18)),
            Event("Letzter Tag", start.AddDays(13).AddHours(20)),
            Event("Zu spät", start.AddDays(14)));
        await fixture.Context.SaveChangesAsync();

        var result = await fixture.Service.GetUpcomingAsync(start, start.AddDays(13));

        Assert.Equal(["Heute", "Letzter Tag"], result.Select(x => x.Title));
    }

    [Fact]
    public async Task GetNextAsync_ReturnsChronologicallyNextFutureEvent()
    {
        await using var fixture = await CalendarFixture.CreateAsync();
        var now = new DateTime(2026, 8, 7, 12, 0, 0);
        fixture.Context.CalendarEvents.AddRange(
            Event("Vergangen", now.AddMinutes(-1)),
            Event("Danach", now.AddDays(1)),
            Event("Als Nächstes", now.AddMinutes(30)));
        await fixture.Context.SaveChangesAsync();

        var result = await fixture.Service.GetNextAsync(now);

        Assert.NotNull(result);
        Assert.Equal("Als Nächstes", result.Title);
    }

    private static CalendarEvent Event(string title, DateTime date) => new()
    {
        Title = title,
        Description = "Beschreibung",
        EventDate = date
    };

    private sealed class CalendarFixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public AppDbContext Context { get; }
        public CalendarEventService Service { get; }

        private CalendarFixture(SqliteConnection connection, AppDbContext context)
        {
            this.connection = connection;
            Context = context;
            Service = new CalendarEventService(context, new TestEnvironment());
        }

        public static async Task<CalendarFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var context = new AppDbContext(options);
            await context.Database.EnsureCreatedAsync();
            return new CalendarFixture(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
