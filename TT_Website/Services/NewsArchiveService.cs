using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class NewsArchiveService(DbContextOptions<AppDbContext> options, IWebHostEnvironment environment)
{
    public async Task<List<NewsPost>> SearchAsync(string search, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(search)) return [];
        var term = search.Trim().ToLowerInvariant();
        await using var context = new AppDbContext(options);
        // SQLite lower() handles ASCII; normalize German uppercase vowels explicitly as well.
        return await context.NewsPosts.AsNoTracking()
            .Where(post => post.IsPublished &&
                (post.Title.ToLower().Replace("Ä", "ä").Replace("Ö", "ö").Replace("Ü", "ü").Replace("ẞ", "ß").Contains(term) ||
                 post.Content.ToLower().Replace("Ä", "ä").Replace("Ö", "ö").Replace("Ü", "ü").Replace("ẞ", "ß").Contains(term)))
            .OrderByDescending(post => post.CreatedAt).ThenByDescending(post => post.Id)
            .Select(post => new NewsPost { Id = post.Id, Title = post.Title, CreatedAt = post.CreatedAt, ImagePath = post.ImagePath })
            .Take(6).ToListAsync(cancellationToken);
    }

    public async Task<(List<NewsPost> Items, int TotalCount)> GetPageAsync(
        int startIndex, int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        // Each virtualized request has its own context, including overlapping scroll requests.
        await using var context = new AppDbContext(options);
        var query = context.NewsPosts.AsNoTracking().Where(post => post.IsPublished);
        var total = await query.CountAsync(cancellationToken);
        var posts = await query.OrderByDescending(post => post.CreatedAt)
            .ThenByDescending(post => post.Id)
            .Skip(startIndex).Take(count).ToListAsync(cancellationToken);
        foreach (var post in posts)
            if (post.GalleryJson is null && WebFilePathValidator.GetExistingPath(environment, post.ImagePath) is null)
                post.ImagePath = null;
        return (posts, total);
    }
}
