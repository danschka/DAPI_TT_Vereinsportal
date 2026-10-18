using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TT_Website.Services;

namespace TT_Website.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData("wwwroot/data.db", ".secrets/key")]
    [InlineData("data.db", "wwwroot/key.txt")]
    public void PublicDatabaseAndKeyLocationsAreRejected(string database, string key)
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = $"Data Source={database}",
            ["DatabaseSecurity:KeyFile"] = key,
            ["DatabaseSecurity:Key"] = database.StartsWith("wwwroot") ? new string('k', 32) : null
        }).Build();
        Assert.Throws<InvalidOperationException>(() => DatabaseSecurity.GetConnectionString(config, root));
    }

    [Fact]
    public void PasswordVerificationAcceptsOnlyCorrectPassword()
    {
        var hash = new PasswordHasher<string>().HashPassword("shared", "example password");
        Assert.True(Program.PasswordsMatch("example password", hash));
        Assert.False(Program.PasswordsMatch("wrong", hash));
        Assert.False(Program.PasswordsMatch("example password", "example password"));
        Assert.False(Program.PasswordsMatch("", null));
        Assert.False(Program.PasswordsMatch(new string('a', 1025), hash));
        Assert.False(Program.PasswordsMatch("password", "AQ=="));
    }

    [Fact]
    public void ExportPreservesDataAndRejectsMissingOrWrongKey()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using (var source = new SqliteConnection($"Data Source={Path.Combine(root, "tt_website.db")};Pooling=False"))
            {
                source.Open();
                using var insert = source.CreateCommand();
                insert.CommandText = "CREATE TABLE sample (value TEXT); INSERT INTO sample VALUES ('preserved');";
                insert.ExecuteNonQuery();
            }
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={Path.Combine(root, "encrypted.db")};Pooling=False"
            }).Build();
            Assert.Throws<InvalidOperationException>(() => DatabaseSecurity.GetConnectionString(configuration, root));
            Assert.Throws<InvalidOperationException>(() => DatabaseSecurity.ExportEncrypted(configuration, root));
            Directory.CreateDirectory(Path.Combine(root, ".secrets"));
            File.WriteAllText(Path.Combine(root, ".secrets", "database.key"), new string('k', 40));
            DatabaseSecurity.ExportEncrypted(configuration, root);
            var connectionString = DatabaseSecurity.GetConnectionString(configuration, root);
            using (var encrypted = new SqliteConnection(connectionString))
            {
                encrypted.Open();
                using var read = encrypted.CreateCommand();
                read.CommandText = "SELECT value FROM sample";
                Assert.Equal("preserved", read.ExecuteScalar());
            }
            foreach (var key in new[] { "", "incorrect key" })
            {
                var settings = new SqliteConnectionStringBuilder(connectionString) { Password = key };
                using var invalid = new SqliteConnection(settings.ToString());
                Assert.Throws<SqliteException>(() =>
                {
                    invalid.Open();
                    using var read = invalid.CreateCommand();
                    read.CommandText = "SELECT * FROM sample";
                    read.ExecuteScalar();
                });
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
