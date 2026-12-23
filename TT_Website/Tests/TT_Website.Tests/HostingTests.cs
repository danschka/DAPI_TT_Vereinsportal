using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using TT_Website.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TT_Website.Data;

namespace TT_Website.Tests;

public sealed class HostingTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tt-hosting-" + Guid.NewGuid().ToString("N"));
    public HostingTests() => Directory.CreateDirectory(root);

    [Fact]
    public void MissingDatabaseIsNotCreated()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Data Source=missing.db",
            ["DatabaseSecurity:Key"] = new string('a', 40)
        }).Build();
        Assert.Throws<FileNotFoundException>(() => DatabaseSecurity.GetConnectionString(config, root));
        Assert.False(File.Exists(Path.Combine(root, "missing.db")));
    }

    [Fact]
    public void BackupIncludesWalAndRemainsEncrypted()
    {
        var original = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "source.db"), Password = new string('k', 40), Pooling = false };
        using var source = new SqliteConnection(original.ToString());
        source.Open();
        using var write = source.CreateCommand();
        write.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE sample (value TEXT); INSERT INTO sample VALUES ('committed WAL');";
        write.ExecuteNonQuery();
        var destination = Path.Combine(root, "backup.db");
        DatabaseMaintenance.Backup(original.ToString(), destination);
        var backup = new SqliteConnectionStringBuilder(original.ToString()) { DataSource = destination, Mode = SqliteOpenMode.ReadOnly };
        DatabaseMaintenance.Verify(backup.ToString());
        using var readConnection = new SqliteConnection(backup.ToString());
        readConnection.Open();
        using var read = readConnection.CreateCommand();
        read.CommandText = "SELECT value FROM sample";
        Assert.Equal("committed WAL", read.ExecuteScalar());
        backup.Password = "wrong password";
        Assert.Throws<SqliteException>(() => DatabaseMaintenance.Verify(backup.ToString()));
        Assert.Throws<IOException>(() => DatabaseMaintenance.Backup(original.ToString(), destination));
    }

    [Fact]
    public async Task ExternalUploadsKeepUrlsAndNeverFallBackToReleaseUploads()
    {
        var web = Path.Combine(root, "wwwroot");
        var external = Path.Combine(root, "persistent");
        Directory.CreateDirectory(Path.Combine(web, "uploads", "gallery"));
        Directory.CreateDirectory(external);
        File.WriteAllText(Path.Combine(web, "uploads", "gallery", "stale.jpg"), "must not be served");
        using var webProvider = new PhysicalFileProvider(web);
        var environment = new TestWebHostEnvironment { ContentRootPath = root, WebRootPath = web, WebRootFileProvider = webProvider };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:UploadsPath"] = external }).Build();
        using var storage = new UploadStorage(environment, config);
        var uploads = new FileUploadService(environment, config);
        using var input = new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jMsUAAAAASUVORK5CYII="));
        var url = await uploads.SaveImageStreamAsync(input, "pixel.png", "gallery", input.Length, 1024);
        Assert.StartsWith("/uploads/gallery/", url);
        Assert.True(File.Exists(Path.Combine(external, "gallery", Path.GetFileName(url))));
        Assert.True(WebFilePathValidator.Exists(environment, url));
        Assert.False(WebFilePathValidator.Exists(environment, "/uploads/gallery/stale.jpg"));
        Assert.False(environment.WebRootFileProvider.GetFileInfo("/uploads/gallery/stale.jpg").Exists);
        uploads.DeleteIfExists(url);
        Assert.False(WebFilePathValidator.Exists(environment, url));
    }

    [Fact]
    public async Task RemoteDocumentsShareOneFetchForConcurrentRequests()
    {
        using var cache = new RemoteDocumentCache();
        var count = 0;
        async Task<string> Fetch() { Interlocked.Increment(ref count); await Task.Delay(20); return "HTML"; }
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => cache.GetAsync(new Uri("https://www.mytischtennis.de/news"), Fetch)));
        Assert.All(results, value => Assert.Equal("HTML", value));
        Assert.Equal(1, count);
    }

    [Fact]
    public void NewerSchemaIsRejectedByOlderRelease()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        database.Database.Migrate();
        database.Database.ExecuteSqlRaw("INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('20990101000000_FutureSchema', '10.0.0')");
        Assert.Throws<InvalidOperationException>(() => DatabaseMaintenance.RequireCurrentSchema(database));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ControlledMigrationBacksUpOldSchemaAndPreservesData(bool useActivationScriptArguments)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "old.db"), Password = new string('m', 40), Pooling = false }.ToString();
        using (var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options))
        {
            database.GetService<IMigrator>().Migrate(database.Database.GetMigrations().First());
            database.Database.ExecuteSqlRaw("CREATE TABLE sentinel (value TEXT); INSERT INTO sentinel VALUES ('keep')");
        }
        var backups = Path.Combine(root, "backups");
        string[] args = useActivationScriptArguments
            ? ["--migrate-database", "--backup-directory", backups] : ["--migrate-database"];
        var configuration = useActivationScriptArguments
            ? new ConfigurationBuilder().AddCommandLine(args).Build()
            : new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["backup-directory"] = backups }).Build();
        Assert.True(DatabaseMaintenance.Run(args, configuration, root, connection));
        using var upgraded = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        DatabaseMaintenance.RequireCurrentSchema(upgraded);
        var backupFile = Assert.Single(Directory.GetFiles(backups));
        var settings = new SqliteConnectionStringBuilder(connection) { DataSource = backupFile };
        using var old = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(settings.ToString()).Options);
        Assert.NotEmpty(old.Database.GetPendingMigrations());
        old.Database.OpenConnection();
        using var read = old.Database.GetDbConnection().CreateCommand();
        read.CommandText = "SELECT value FROM sentinel";
        Assert.Equal("keep", read.ExecuteScalar());
    }

    public void Dispose() => Directory.Delete(root, true);
}
