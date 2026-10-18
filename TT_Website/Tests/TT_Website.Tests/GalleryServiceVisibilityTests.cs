using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace TT_Website.Tests;

public class GalleryServiceVisibilityTests
{
    [Fact]
    public async Task PublicCmsPageDoesNotExposeAssignedPrivateGroups()
    {
        await using var fixture = await GalleryFixture.CreateAsync();
        var page = await fixture.Pages.GetBySlugAsync("test-page");
        Assert.NotNull(page);
        Assert.True(Assert.Single(page.GalleryGroups).GalleryGroup!.IsPublic);
    }
    [Theory]
    [InlineData("/uploads/public.jpg", null, true)]
    [InlineData("/uploads/internal.jpg", null, false)]
    [InlineData("/uploads/INTERNAL.jpg", null, false)]
    [InlineData("/uploads/gallery/unassigned.jpg", null, false)]
    [InlineData("/uploads/internal.jpg", "Other", false)]
    [InlineData("/uploads/internal.jpg", "Member", true)]
    [InlineData("/uploads/internal.jpg", "Admin", true)]
    [InlineData("/uploads/news/image.jpg", null, true)]
    [InlineData("/", null, true)]
    public async Task DirectFileAccess_EnforcesGalleryVisibility(string path, string? role, bool expected)
    {
        await using var fixture = await GalleryFixture.CreateAsync();
        var request = new DefaultHttpContext();
        request.Request.Path = path;
        if (role is not null) request.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
        var served = false;
        await fixture.Middleware.InvokeAsync(request, _ => { served = true; return Task.CompletedTask; });
        Assert.Equal(expected, served);
        if (!expected) Assert.Equal(404, request.Response.StatusCode);
        if (path.Contains("internal", StringComparison.OrdinalIgnoreCase))
            Assert.Equal("private, no-store", request.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task PublicArchive_ReturnsOnlyPublicGroups()
    {
        await using var fixture = await GalleryFixture.CreateAsync();

        var groups = await fixture.Service.GetPublicGroupsAsync();

        var group = Assert.Single(groups);
        Assert.Equal("Öffentlich", group.Name);
    }

    [Fact]
    public async Task MemberGallery_ReturnsPublicAndInternalGroups()
    {
        await using var fixture = await GalleryFixture.CreateAsync();

        var groups = await fixture.Service.GetMemberGroupsAsync();

        Assert.Equal(2, groups.Count);
        Assert.Contains(groups, x => x.Name == "Öffentlich");
        Assert.Contains(groups, x => x.Name == "Intern");
    }

    private sealed class GalleryFixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        private readonly AppDbContext context;
        private readonly string webRoot;
        public GalleryService Service { get; }
        public GalleryAccessMiddleware Middleware { get; }
        public ContentPageService Pages { get; }

        private GalleryFixture(SqliteConnection connection, AppDbContext context, GalleryService service, string webRoot)
        {
            this.connection = connection;
            this.context = context;
            Service = service;
            this.webRoot = webRoot;
            Middleware = new GalleryAccessMiddleware(context, new TestEnvironment { WebRootPath = webRoot });
            Pages = new ContentPageService(context, new TestEnvironment { WebRootPath = webRoot });
        }

        public static async Task<GalleryFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var context = new AppDbContext(options);
            await context.Database.EnsureCreatedAsync();

            var webRoot = Path.Combine(Path.GetTempPath(), $"tt-gallery-tests-{Guid.NewGuid():N}");
            var uploadDirectory = Path.Combine(webRoot, "uploads");
            Directory.CreateDirectory(uploadDirectory);
            await File.WriteAllBytesAsync(Path.Combine(uploadDirectory, "public.jpg"), [1]);
            await File.WriteAllBytesAsync(Path.Combine(uploadDirectory, "internal.jpg"), [1]);

            context.GalleryGroups.AddRange(
                CreateGroup("Öffentlich", true, "/uploads/public.jpg"),
                CreateGroup("Intern", false, "/uploads/internal.jpg"));
            await context.SaveChangesAsync();

            context.ContentPages.Add(new ContentPage
            {
                Title = "Test", Slug = "test-page",
                GalleryGroups = context.GalleryGroups.Local.Select(group => new ContentPageGalleryGroup { GalleryGroupId = group.Id }).ToList()
            });
            await context.SaveChangesAsync();

            var environment = new TestEnvironment { WebRootPath = webRoot };
            return new GalleryFixture(connection, context, new GalleryService(context, environment), webRoot);
        }

        public async ValueTask DisposeAsync()
        {
            await context.DisposeAsync();
            await connection.DisposeAsync();
            if (Directory.Exists(webRoot)) Directory.Delete(webRoot, recursive: true);
        }

        private static GalleryGroup CreateGroup(string name, bool isPublic, string path) => new()
        {
            Name = name,
            IsPublic = isPublic,
            Images =
            [
                new GalleryGroupImage
                {
                    GalleryImage = new GalleryImage { Title = name, ImagePath = path }
                }
            ]
        };
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
