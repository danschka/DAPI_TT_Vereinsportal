using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class DraftService(DbContextOptions<AppDbContext> options, PortalAdmin admin, NoticeEvents events)
{
    public async Task<List<InstagramImport>> List()
    {
        await admin.Require();
        await using var db = new AppDbContext(options);
        return await db.InstagramImports.Where(d => d.Status != ReviewState.ImportFailed)
            .OrderByDescending(d => d.Created).ToListAsync();
    }

    public async Task<InstagramImport?> Get(int id)
    {
        await admin.Require();
        await using var db = new AppDbContext(options);
        return await db.InstagramImports.SingleOrDefaultAsync(d => d.Id == id && d.Status != ReviewState.ImportFailed);
    }

    public static bool ValidSource(string? value) => string.IsNullOrWhiteSpace(value) ||
        Uri.TryCreate(value, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort &&
        u.UserInfo.Length == 0 && u.Host is "www.instagram.com" or "instagram.com" &&
        System.Text.RegularExpressions.Regex.IsMatch(u.AbsolutePath, @"^/(?:[\w.]+/)?(?:p|reels?|tv)/[\w-]+/?$");

    public static void Validate(NewsPost post)
    {
        if (string.IsNullOrWhiteSpace(post.Title) || post.Title.Length > 240 ||
            string.IsNullOrWhiteSpace(post.Content) && post.Photos.Count == 0 && string.IsNullOrWhiteSpace(post.Source))
            throw new InvalidOperationException("Bitte einen Titel (max. 240 Zeichen) und Text, Bild oder Quelle angeben.");
        if (!ValidSource(post.Source) || !ValidSource(post.VideoSource)) throw new InvalidOperationException("Bitte einen gültigen Instagram-Beitragslink verwenden.");
        if (post.Photos.Any(p => p.Alt.Length > 300)) throw new InvalidOperationException("Alternativtext zu lang.");
    }

    public async Task<int?> Change(int id, int revision, ReviewState target, NewsPost? edit = null, string? reason = null)
    {
        var me = await admin.Require();
        await using var db = new AppDbContext(options);
        await using var tx = await db.Database.BeginTransactionAsync();
        var row = await db.InstagramImports.SingleOrDefaultAsync(d => d.Id == id);
        var restore = row?.Status == ReviewState.Rejected && target == ReviewState.Pending && edit == null;
        if (row == null || row.Revision != revision || !restore && row.Status != ReviewState.Pending ||
            target == ReviewState.ImportFailed || (edit != null && target != ReviewState.Pending))
            throw new InvalidOperationException("Der Entwurf wurde bereits geändert. Bitte neu laden.");
        row.Revision++;
        row.Changed = DateTime.UtcNow;
        row.Status = target;
        if (restore)
        {
            row.Round++;
            row.Editor = me;
        }
        else if (target == ReviewState.Pending)
        {
            if (edit == null) throw new InvalidOperationException("Änderung fehlt.");
            Validate(edit);
            edit.Id = 0;
            edit.Imported = true;
            edit.IsPublished = false;
            row.Draft = edit;
            row.Editor = me;
        }
        else
        {
            row.Decided = DateTime.UtcNow;
            row.Reviewer = me;
            if (target == ReviewState.Rejected)
                row.Reason = reason?.Trim()[..Math.Min(reason.Trim().Length, 500)];
            else if (target == ReviewState.Accepted)
            {
                var post = row.Draft;
                Validate(post);
                post.Id = 0;
                post.IsPublished = true;
                db.NewsPosts.Add(post);
                await db.SaveChangesAsync();
                row.NewsId = post.Id;
            }
            else throw new InvalidOperationException("Ungültige Entscheidung.");
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        events.Notify();
        return row.NewsId;
    }
}
