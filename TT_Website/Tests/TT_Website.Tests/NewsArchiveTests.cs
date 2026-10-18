using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class NewsArchiveTests
{
    [Fact]
    public async Task SearchFiltersDraftsMatchesGermanTextAndLimitsResultsWithoutLoadingContent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var posts = Enumerable.Range(1, 9).Select(index => new NewsPost
        {
            Title = $"ÄNDERUNG {index}", Content = "Große Überraschung", IsPublished = index != 9,
            CreatedAt = new DateTime(2026, 10, 18)
        }).ToList();
        context.NewsPosts.AddRange(posts);
        await context.SaveChangesAsync();
        var service = new NewsArchiveService(options, new TestWebHostEnvironment());
        var results = await service.SearchAsync("  änderung  ");
        Assert.Equal(6, results.Count);
        Assert.Equal(posts.Where(post => post.IsPublished).OrderByDescending(post => post.Id).Take(6).Select(post => post.Id), results.Select(post => post.Id));
        Assert.All(results, post => Assert.Empty(post.Content));
        Assert.Equal(6, (await service.SearchAsync("ÜBERRASCHUNG")).Count);
        Assert.Empty(await service.SearchAsync("%"));
        Assert.Empty(await service.SearchAsync(" "));
    }

    [Fact]
    public async Task PagesOnlyPublishedNewsWithStableOrderingAndCorrectTotal()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var date = new DateTime(2026, 10, 18);
        var posts = Enumerable.Range(1, 13).Select(index => new NewsPost
        {
            Title = $"News {index}", CreatedAt = date, IsPublished = index != 7
        }).ToList();
        context.NewsPosts.AddRange(posts);
        await context.SaveChangesAsync();
        var service = new NewsArchiveService(options, new TestWebHostEnvironment());
        var first = await service.GetPageAsync(0, 5);
        var second = await service.GetPageAsync(5, 5);
        var last = await service.GetPageAsync(10, 5);
        Assert.Equal(12, first.TotalCount);
        Assert.Equal(5, first.Items.Count);
        Assert.Equal(5, second.Items.Count);
        Assert.Equal(2, last.Items.Count);
        Assert.Equal(posts.Where(post => post.IsPublished).OrderByDescending(post => post.Id).Select(post => post.Id),
            first.Items.Concat(second.Items).Concat(last.Items).Select(post => post.Id));
        Assert.Empty((await service.GetPageAsync(12, 5)).Items);
        var latest = await new NewsService(context, new TestWebHostEnvironment()).GetLatestAsync(5);
        Assert.Equal(first.Items.Select(post => post.Id), latest.Select(post => post.Id));
    }

    [Fact]
    public async Task ScrollRequestsHonorCancellation()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        var service = new NewsArchiveService(options, new TestWebHostEnvironment());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetPageAsync(0, 5, cancellation.Token));
    }
}
