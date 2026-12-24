using Microsoft.EntityFrameworkCore;
using TT_Website.Models;

namespace TT_Website.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<InstagramConnection> InstagramConnections => Set<InstagramConnection>();
    public DbSet<InstagramImport> InstagramImports => Set<InstagramImport>();
    public DbSet<NewsAsset> NewsAssets => Set<NewsAsset>();
    public DbSet<NoticeRead> NoticeReads => Set<NoticeRead>();
    public DbSet<MemberMessage> MemberMessages => Set<MemberMessage>();
    public DbSet<Sponsor> Sponsors => Set<Sponsor>();
    public DbSet<GalleryImage> GalleryImages => Set<GalleryImage>();
    public DbSet<GalleryGroup> GalleryGroups => Set<GalleryGroup>();
    public DbSet<GalleryGroupImage> GalleryGroupImages => Set<GalleryGroupImage>();
    public DbSet<PageGalleryAssignment> PageGalleryAssignments => Set<PageGalleryAssignment>();
    public DbSet<DownloadDocument> DownloadDocuments => Set<DownloadDocument>();
    public DbSet<MembershipApplication> MemberApplications => Set<MembershipApplication>();
    public DbSet<NewsPost> NewsPosts => Set<NewsPost>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamRound> TeamRounds => Set<TeamRound>();
    public DbSet<ContentPage> ContentPages => Set<ContentPage>();
    public DbSet<ContentPageGalleryGroup> ContentPageGalleryGroups => Set<ContentPageGalleryGroup>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InstagramImport>().HasIndex(x => new { x.Account, x.MediaId }).IsUnique();
        modelBuilder.Entity<InstagramImport>().HasIndex(x => new { x.Status, x.Created });
        modelBuilder.Entity<InstagramImport>().HasOne<NewsPost>().WithOne()
            .HasForeignKey<InstagramImport>(x => x.NewsId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<NoticeRead>().HasKey(x => new { x.Admin, x.Notice });
        modelBuilder.Entity<MemberMessage>().HasIndex(x => new { x.Completed, x.Next });
        modelBuilder.Entity<MemberMessage>().HasIndex(x => new { x.Fingerprint, x.Received });
        modelBuilder.Entity<NewsAsset>().HasIndex(x => x.Added);

        modelBuilder.Entity<CalendarEvent>()
            .HasIndex(x => new { x.CalendarName, x.ImportId })
            .IsUnique();

        modelBuilder.Entity<GalleryGroupImage>()
            .HasIndex(x => new { x.GalleryGroupId, x.GalleryImageId })
            .IsUnique();

        modelBuilder.Entity<PageGalleryAssignment>()
            .HasIndex(x => x.PageKey)
            .IsUnique();

        modelBuilder.Entity<TeamRound>()
            .HasIndex(x => new { x.TeamId, x.RoundName })
            .IsUnique();

        modelBuilder.Entity<ContentPage>()
            .HasIndex(x => x.Slug)
            .IsUnique();

        modelBuilder.Entity<ContentPage>()
            .HasOne(x => x.Parent)
            .WithMany(x => x.Children)
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ContentPageGalleryGroup>()
            .HasIndex(x => new { x.ContentPageId, x.GalleryGroupId })
            .IsUnique();

        modelBuilder.Entity<SiteSetting>()
            .HasIndex(x => x.Key)
            .IsUnique();
    }
}
