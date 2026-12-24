using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class PortalAdmin(AuthenticationStateProvider auth)
{
    public async Task<string> Require()
    {
        var user = (await auth.GetAuthenticationStateAsync()).User;
        if (!PageRoutes.CanPreview(user)) throw new UnauthorizedAccessException();
        return user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "shared";
    }
}

public sealed class NoticeEvents
{
    public event Action? Changed;
    public void Notify()
    {
        if (Changed is not { } subscribers) return;
        foreach (Action callback in subscribers.GetInvocationList())
        {
            // A disconnected circuit must not interrupt delivery to other sessions.
            try { callback(); }
            catch (ObjectDisposedException) { }
        }
    }
}

public record Notice(string Key, string Title, string Text, DateTime At, bool Done, bool Read, string Url)
{
    public bool Member => Key.StartsWith("member-");
    public bool Unread => !Read && !Done;
    public string When => (DateTime.UtcNow - At).TotalMinutes switch
    {
        < 1 => "gerade eben",
        < 60 and var m => $"vor {(int)m} Min.",
        < 1440 and var m => $"vor {(int)m / 60} Std.",
        _ => PortalTime.Display(At)
    };
}

public static class PortalTime
{
    public static DateTime Berlin(DateTime date) => TimeZoneInfo.ConvertTimeFromUtc(
        DateTime.SpecifyKind(date, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
    public static string Display(DateTime? date) => date.HasValue ? Berlin(date.Value).ToString("dd.MM.yyyy HH:mm") : "–";
}

// A single record is the source of truth for both its notice and its global state.
public sealed class Notifications(DbContextOptions<AppDbContext> options, PortalAdmin admin, NoticeEvents events)
{
    private sealed record DraftNotice(int Id, DateTime Created, ReviewState Status, int Round, string Title);

    public async Task<List<Notice>> List()
    {
        var me = await admin.Require();
        await using var db = new AppDbContext(options);
        var read = await db.NoticeReads.Where(r => r.Admin == me).Select(r => r.Notice).ToHashSetAsync();
        var members = await db.MemberApplications.Select(a => new { a.Id, a.SubmittedAt, a.CompletedAt }).ToListAsync();
        var drafts = await db.Database.SqlQueryRaw<DraftNotice>("""
            SELECT Id, Created, Status, Round, json_extract(Snapshot,'$.Title') AS Title
            FROM InstagramImports WHERE Status <> 3
            """).ToListAsync();
        var list = members.Select(a => new Notice($"member-{a.Id}", "Neuer Mitgliedsantrag eingegangen",
            "Antrag prüfen", a.SubmittedAt.ToUniversalTime(), a.CompletedAt.HasValue, read.Contains($"member-{a.Id}"),
            $"/admin/member-applications/{a.Id}")).ToList();
        foreach (var d in drafts)
        {
            var key = $"draft-{d.Id}-{d.Round}";
            var title = d.Title;
            list.Add(new(key, "Neuer News-Entwurf aus Instagram", title, d.Created,
                d.Status != ReviewState.Pending, read.Contains(key), $"/admin/drafts/{d.Id}"));
        }
        return list.OrderByDescending(n => n.At).ToList();
    }

    public async Task Read(string? key = null)
    {
        var me = await admin.Require();
        var matches = (await List()).Where(n => n.Unread && (key == null || n.Key == key)).ToList();
        if (matches.Count == 0) return;
        await using var db = new AppDbContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var n in matches)
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT OR IGNORE INTO NoticeReads (Admin,Notice,ReadAt) VALUES ({me},{n.Key},{DateTime.UtcNow})");
        await transaction.CommitAsync();
        events.Notify();
    }

    public async Task<bool> Complete(int id)
    {
        var me = await admin.Require();
        await using var db = new AppDbContext(options);
        var count = await db.MemberApplications.Where(x => x.Id == id && x.CompletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CompletedBy, me).SetProperty(a => a.CompletedAt, DateTime.UtcNow));
        events.Notify();
        return count == 1;
    }
}
