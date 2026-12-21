using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public class ContentPageService
{
    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _environment;

    public ContentPageService(AppDbContext context, IWebHostEnvironment environment)
    {
        _context = context;
        _environment = environment;
    }

    public async Task<List<ContentPage>> GetAllAsync()
    {
        return await _context.ContentPages
            .AsNoTracking()
            .Include(x => x.Parent)
            .Include(x => x.GalleryGroups)
            .ThenInclude(x => x.GalleryGroup)
            .OrderBy(x => x.ParentId != null)
            .ThenBy(x => x.ParentId)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Title)
            .ToListAsync();
    }

    public async Task<List<ContentPage>> GetNavigationAsync()
    {
        return await _context.ContentPages
            .Include(x => x.Children.Where(child => child.IsActive && child.ShowInNavigation).OrderBy(child => child.SortOrder))
            .Where(x => x.IsActive && x.ParentId == null &&
                (x.ShowInNavigation || x.Slug == "news" || x.Slug == "training" || x.Slug == "kontakt"))
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Title)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<ContentPage?> GetByIdAsync(int id)
    {
        return await _context.ContentPages
            .AsNoTracking()
            .Include(x => x.GalleryGroups)
            .ThenInclude(x => x.GalleryGroup)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<List<ActionCard>> GetActionCardsAsync(int parentId)
    {
        var children = await _context.ContentPages.AsNoTracking().AsSplitQuery()
            .Where(p => p.ParentId == parentId && p.IsActive && p.Parent!.IsActive && p.Parent.Slug == "aktionen")
            .Include(p => p.GalleryGroups.Where(g => g.GalleryGroup!.IsPublic))
            .ThenInclude(g => g.GalleryGroup).ThenInclude(g => g!.Images).ThenInclude(i => i.GalleryImage)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Title)
            .ToListAsync();

        return children.Select(page =>
        {
            var images = CmsContentParser.Parse(page.Content).Select(b => b.ImagePath)
                .Concat(page.GalleryGroups.OrderBy(g => g.SortOrder)
                    .SelectMany(g => g.GalleryGroup!.Images.OrderBy(i => i.SortOrder))
                    .Select(i => i.GalleryImage?.ImagePath));
            var cover = images.FirstOrDefault(path => WebFilePathValidator.Exists(_environment, path));
            return new ActionCard(page.Slug, page.Title, PageRoutes.Url(page), cover);
        }).ToList();
    }

    public async Task<ContentPage?> GetBySlugAsync(string slug)
    {
        var page = await _context.ContentPages
            .AsSplitQuery()
            .Include(x => x.GalleryGroups.OrderBy(group => group.SortOrder))
            .ThenInclude(x => x.GalleryGroup)
            .ThenInclude(x => x!.Images.OrderBy(image => image.SortOrder))
            .ThenInclude(x => x.GalleryImage)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && x.IsActive && (x.Parent == null || x.Parent.IsActive));

        RemoveMissingPageGalleryImages(page);
        return page;
    }

    public static string CreateSlug(string title) =>
        System.Text.RegularExpressions.Regex.Replace(NormalizeSlug(title), "[^a-z0-9]+", "-").Trim('-');

    public async Task<ContentPage> CreateAsync(string title, int? parentId)
    {
        var slug = CreateSlug(title);
        if (slug.Length == 0 || title.Trim().Length > 120)
            throw new InvalidOperationException("Bitte einen Titel mit Buchstaben oder Zahlen und höchstens 120 Zeichen eingeben.");
        if (await _context.ContentPages.AnyAsync(x => x.Slug == slug))
            throw new InvalidOperationException("Diese Seitenadresse ist bereits vergeben. Bitte einen anderen Titel wählen.");

        if (parentId.HasValue)
        {
            var parent = await _context.ContentPages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == parentId);
            if (parent is null || !PageRoutes.IsMenuParent(parent))
                throw new InvalidOperationException("Bitte eine gültige Hauptseite wählen.");
        }

        var page = new ContentPage
        {
            Title = title.Trim(), Slug = slug, ParentId = parentId, IsActive = false,
            SortOrder = (await _context.ContentPages.Where(x => x.ParentId == parentId)
                .MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1
        };
        _context.ContentPages.Add(page);
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            _context.Entry(page).State = EntityState.Detached;
            throw new InvalidOperationException("Die Seite konnte nicht angelegt werden. Bitte Seitenadresse und Hauptseite prüfen.");
        }
        return page;
    }

    public async Task SetActiveAsync(int id, bool active)
    {
        var page = await _context.ContentPages.FindAsync(id);
        if (page is null) throw new InvalidOperationException("Diese Seite wurde bereits gelöscht.");
        if (page.Slug == "startseite") throw new InvalidOperationException("Die Startseite bleibt aktiv.");
        page.IsActive = active;
        if (active && page.ParentId.HasValue) page.ShowInNavigation = true;
        page.UpdatedAt = DateTime.Now;
        await _context.SaveChangesAsync();
    }

    public async Task UpdateContentAsync(ContentPage page, bool publish = false)
    {
        var tableIds = CmsContentParser.Parse(page.Content).Where(block => block.TableId.HasValue)
            .Select(block => block.TableId!.Value).Distinct().ToArray();
        await using var transaction = tableIds.Length > 0 ? await _context.Database.BeginTransactionAsync() : null;
        if (tableIds.Length > 0 && await _context.SiteSettings.CountAsync(s =>
                s.Key.StartsWith(PageTableService.Prefix) && tableIds.Contains(s.Id)) != tableIds.Length)
            throw new InvalidOperationException("Eine ausgewählte Tabelle ist nicht mehr verfügbar. Bitte den Abschnitt entfernen oder eine andere Tabelle auswählen.");

        var existing = await _context.ContentPages.FindAsync(page.Id);

        if (existing is null)
            throw new InvalidOperationException("Diese Seite wurde bereits gelöscht.");

        if (publish)
        {
            existing.IsActive = true;
            if (existing.ParentId.HasValue) existing.ShowInNavigation = true;
        }
        existing.Title = page.Title.Trim();
        existing.Summary = page.Summary?.Trim();
        existing.Content = page.Content?.Trim() ?? "";
        existing.LayoutStyle = NormalizeLayoutStyle(page.LayoutStyle);
        existing.ExternalUrl = page.ExternalUrl?.Trim();

        if (existing.Slug == "vereinslokal")
        {
            existing.ShowMap = page.ShowMap;
            existing.MapAddress = page.MapAddress?.Trim();
            existing.MapEmbedUrl = page.MapEmbedUrl?.Trim();
        }

        existing.UpdatedAt = DateTime.Now;
        await _context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var page = await _context.ContentPages
            .Include(x => x.Children)
            .Include(x => x.GalleryGroups)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (page is null) return;
        if (page.Slug == "startseite") throw new InvalidOperationException("Die Startseite wird benötigt.");
        if (page.Children.Count > 0)
            throw new InvalidOperationException("Bitte zuerst die Unterseiten löschen.");

        _context.ContentPageGalleryGroups.RemoveRange(page.GalleryGroups);
        _context.ContentPages.Remove(page);
        await _context.SaveChangesAsync();
    }

    public async Task AssignGalleryGroupAsync(int pageId, int groupId)
    {
        var exists = await _context.ContentPageGalleryGroups
            .AnyAsync(x => x.ContentPageId == pageId && x.GalleryGroupId == groupId);

        if (exists)
            return;

        var nextOrder = await _context.ContentPageGalleryGroups
            .Where(x => x.ContentPageId == pageId)
            .Select(x => (int?)x.SortOrder)
            .MaxAsync() ?? 0;

        _context.ContentPageGalleryGroups.Add(new ContentPageGalleryGroup
        {
            ContentPageId = pageId,
            GalleryGroupId = groupId,
            SortOrder = nextOrder + 1
        });

        await _context.SaveChangesAsync();
    }

    public async Task RemoveGalleryAssignmentAsync(int assignmentId)
    {
        var assignment = await _context.ContentPageGalleryGroups.FindAsync(assignmentId);

        if (assignment is null)
            return;

        _context.ContentPageGalleryGroups.Remove(assignment);
        await _context.SaveChangesAsync();
    }

    public static string NormalizeSlug(string value)
    {
        return value
            .Trim()
            .ToLowerInvariant()
            .Replace("ä", "ae")
            .Replace("ö", "oe")
            .Replace("ü", "ue")
            .Replace("ß", "ss")
            .Replace(" ", "-");
    }

    public static string NormalizeLayoutStyle(string? value)
    {
        return value is "single" or "image-left" or "image-right" or "images-bottom"
            ? value
            : "cards";
    }

    private void RemoveMissingPageGalleryImages(ContentPage? page)
    {
        if (page is null)
            return;

        page.GalleryGroups = page.GalleryGroups.Where(x => x.GalleryGroup?.IsPublic == true).ToList();
        foreach (var assignment in page.GalleryGroups)
        {
            if (assignment.GalleryGroup is null)
                continue;

            assignment.GalleryGroup.Images = assignment.GalleryGroup.Images
                .Where(image => image.GalleryImage is not null
                    && WebFilePathValidator.Exists(_environment, image.GalleryImage.ImagePath))
                .ToList();
        }
    }
}
