using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public class ContentPageService
{
    private const string ChairContactKey = "kontakt_chair";
    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _environment;
    private readonly PageNavigationChanges? _navigation;

    public ContentPageService(AppDbContext context, IWebHostEnvironment environment, PageNavigationChanges? navigation = null)
    {
        _context = context;
        _environment = environment;
        _navigation = navigation;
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

    public async Task<List<ContentPage>> GetNavigationAsync(ClaimsPrincipal? viewer = null)
    {
        var canPreview = PageRoutes.CanPreview(viewer);
        var pages = await _context.ContentPages.AsNoTracking()
            .Where(x => canPreview || (x.IsActive && (x.Parent == null || x.Parent.IsActive) &&
                (x.ShowInNavigation || (x.ParentId == null && (x.Slug == "news" || x.Slug == "training" || x.Slug == "kontakt")))))
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Title)
            .Select(x => new ContentPage
            {
                Id = x.Id, Slug = x.Slug, Title = x.Title, ExternalUrl = x.ExternalUrl, ParentId = x.ParentId,
                IsActive = x.IsActive, ShowInNavigation = x.ShowInNavigation, SortOrder = x.SortOrder
            })
            .ToListAsync();
        var children = pages.ToLookup(x => x.ParentId);
        var parents = children[null].ToList();
        foreach (var parent in parents)
        {
            parent.Children = children[parent.Id].ToList();
            foreach (var child in parent.Children) child.Parent = parent;
        }
        return parents;
    }

    public async Task<ContentPage?> GetByIdAsync(int id)
    {
        return await _context.ContentPages
            .AsNoTracking()
            .Include(x => x.GalleryGroups)
            .ThenInclude(x => x.GalleryGroup)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<List<ActionCard>> GetActionCardsAsync(int parentId, bool includeDrafts = false)
    {
        var children = await _context.ContentPages.AsNoTracking().AsSplitQuery()
            .Where(p => p.ParentId == parentId && p.Parent!.Slug == "aktionen" && (includeDrafts || (p.IsActive && p.Parent.IsActive)))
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
            return new ActionCard(page.Slug, page.Title, PageRoutes.Url(page), cover, page.Id, page.IsActive);
        }).ToList();
    }

    public async Task<ContentPage?> GetBySlugAsync(string slug, ClaimsPrincipal? viewer = null)
    {
        var canPreview = PageRoutes.CanPreview(viewer);
        var page = await _context.ContentPages
            .AsSplitQuery()
            .Include(x => x.Parent)
            .Include(x => x.GalleryGroups.OrderBy(group => group.SortOrder))
            .ThenInclude(x => x.GalleryGroup)
            .ThenInclude(x => x!.Images.OrderBy(image => image.SortOrder))
            .ThenInclude(x => x.GalleryImage)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && (canPreview || (x.IsActive && (x.Parent == null || x.Parent.IsActive))));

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
        _navigation?.Notify();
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
        _navigation?.Notify();
    }

    public async Task<ChairContact> GetChairContactAsync()
    {
        var json = await _context.SiteSettings.Where(s => s.Key == ChairContactKey)
            .Select(s => s.Value).SingleOrDefaultAsync();
        return json is null ? new() : JsonSerializer.Deserialize<ChairContact>(json) ?? new();
    }

    private async Task SetChairContactAsync(ChairContact contact)
    {
        var normalized = contact.Normalized();
        var setting = await _context.SiteSettings.SingleOrDefaultAsync(s => s.Key == ChairContactKey);
        if (!normalized.HasDetails)
        {
            if (setting is not null) _context.SiteSettings.Remove(setting);
            return;
        }
        if (setting is null)
        {
            setting = new SiteSetting { Key = ChairContactKey };
            _context.SiteSettings.Add(setting);
        }
        setting.Value = JsonSerializer.Serialize(normalized);
        setting.UpdatedAt = DateTime.Now;
    }

    public async Task UpdateContentAsync(ContentPage page, bool publish = false, ChairContact? chair = null)
    {
        var blocks = CmsContentParser.Parse(page.Content);
        foreach (var card in blocks.Where(b => b.IsCard))
        {
            var automatic = card.ActionPageId.HasValue;
            if (!automatic && string.IsNullOrWhiteSpace(card.ImageCaption))
                throw new InvalidOperationException("Bitte für jede Karte eine Unterschrift eingeben.");
            if ((!automatic || !string.IsNullOrWhiteSpace(card.CardUrl)) && SafeUrls.CardLinkOrNull(card.CardUrl) is null)
                throw new InvalidOperationException("Bitte für jede Karte einen gültigen Link eingeben, z. B. /kontakt oder https://example.org.");
            if ((!automatic || card.HasImage) && (!WebFilePathValidator.Exists(_environment, card.ImagePath)
                || !card.ImagePath!.StartsWith("/uploads/pages/", StringComparison.Ordinal) || card.ImagePath.Contains("..") || card.ImagePath.Contains('\\')))
                throw new InvalidOperationException("Bitte für jede eigene Karte ein Bild hochladen.");
        }
        var tableIds = blocks.Where(block => block.TableId.HasValue)
            .Select(block => block.TableId!.Value).Distinct().ToArray();
        await using var transaction = tableIds.Length > 0 ? await _context.Database.BeginTransactionAsync() : null;
        if (tableIds.Length > 0 && await _context.SiteSettings.CountAsync(s =>
                s.Key.StartsWith(PageTableService.Prefix) && tableIds.Contains(s.Id)) != tableIds.Length)
            throw new InvalidOperationException("Ein ausgewähltes Diagramm ist nicht mehr verfügbar. Bitte den Abschnitt entfernen oder ein anderes Diagramm auswählen.");

        var existing = await _context.ContentPages.FindAsync(page.Id);

        if (existing is null)
            throw new InvalidOperationException("Diese Seite wurde bereits gelöscht.");

        if (existing.Slug == "kontakt" && chair is not null)
            await SetChairContactAsync(chair);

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
        _navigation?.Notify();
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

        if (page.Slug == "kontakt") await SetChairContactAsync(new());
        _context.ContentPageGalleryGroups.RemoveRange(page.GalleryGroups);
        _context.ContentPages.Remove(page);
        await _context.SaveChangesAsync();
        _navigation?.Notify();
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
