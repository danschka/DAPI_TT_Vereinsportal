using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class PageTableService(AppDbContext db)
{
    internal const string Prefix = "page_table_";

    public async Task<Dictionary<int, PageTable>> LoadAsync(int[]? ids = null)
    {
        var query = db.SiteSettings.AsNoTracking().Where(s => s.Key.StartsWith(Prefix));
        if (ids is not null) query = query.Where(s => ids.Contains(s.Id));
        var records = await query.Select(s => new { s.Id, s.Value }).ToListAsync();
        return records.ToDictionary(s => s.Id, s => JsonSerializer.Deserialize<PageTable>(s.Value)!);
    }

    public async Task<int> SaveAsync(int? id, PageTable table)
    {
        table.Name = table.Name.Trim();
        table.Validate();
        SiteSetting setting;
        if (id.HasValue)
        {
            setting = await db.SiteSettings.SingleOrDefaultAsync(s => s.Id == id && s.Key.StartsWith(Prefix))
                ?? throw new InvalidDataException("Das Diagramm wurde bereits gelöscht.");
        }
        else
        {
            setting = new SiteSetting { Key = Prefix + Guid.NewGuid().ToString("N") };
            db.SiteSettings.Add(setting);
        }
        setting.Value = JsonSerializer.Serialize(table);
        setting.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return setting.Id;
    }

    public async Task DeleteAsync(int id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var pages = await db.ContentPages.AsNoTracking().Where(p => p.Content.Contains("TableId"))
            .Select(p => new { p.Title, p.Content }).ToListAsync();
        var usedBy = pages.Where(p => CmsContentParser.Parse(p.Content).Any(b => b.TableId == id))
            .Select(p => p.Title).ToList();
        if (usedBy.Count > 0)
            throw new InvalidDataException($"Bitte das Diagramm zuerst aus folgenden Seiten entfernen: {string.Join(", ", usedBy)}.");
        await db.SiteSettings.Where(s => s.Id == id && s.Key.StartsWith(Prefix)).ExecuteDeleteAsync();
        await transaction.CommitAsync();
    }
}
