using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.DataProtection;
using TT_Website.Data;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class EmailConfigurationTests
{
    [Fact]
    public async Task AdminSettingsAreEncryptedOverrideConfigurationAndPreserveBlankPassword()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        database.Database.EnsureCreated();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailSettings:SmtpServer"] = "old.example.org",
            ["EmailSettings:ToEmail"] = "recipient@example.org"
        }).Build();
        var settings = new SiteSettingsService(database);
        var provider = new EphemeralDataProtectionProvider();
        var smtp = new EmailSettingsService(settings, configuration, provider);
        await smtp.SaveAsync(new EmailDeliverySettings
        {
            Server = "smtp.example.org", Port = 465, FromEmail = "club@example.org",
            Username = "account-id", Password = " secret-with-spaces ", Security = "SslOnConnect"
        });
        var stored = await settings.GetValueAsync(EmailSettingsService.SettingsKey);
        Assert.DoesNotContain("secret-with-spaces", stored!);
        Assert.DoesNotContain("account-id", stored!);
        var reloaded = new EmailSettingsService(settings, configuration, provider);
        var edited = await reloaded.GetAsync();
        Assert.Equal("smtp.example.org", edited.Server);
        Assert.Equal(" secret-with-spaces ", edited.Password);
        edited.Password = "";
        edited.Port = 587;
        edited.Security = "StartTls";
        await reloaded.SaveAsync(edited);
        Assert.Equal(" secret-with-spaces ", (await reloaded.GetAsync()).Password);
        Assert.Equal(587, (await reloaded.GetAsync()).Port);
        using var http = new HttpClient();
        Assert.True((await new EmailService(configuration, settings, reloaded, new GraphMailSender(http)).GetConfigurationStatusAsync()).IsConfigured);
        edited.Password = "replacement";
        await reloaded.SaveAsync(edited);
        Assert.Equal("replacement", (await smtp.GetAsync()).Password);
    }

    [Theory]
    [InlineData(0, "StartTls")]
    [InlineData(65536, "StartTls")]
    [InlineData(587, "None")]
    public async Task InvalidAdminSettingsDoNotOverwriteStoredCredentials(int port, string security)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        database.Database.EnsureCreated();
        var settings = new SiteSettingsService(database);
        var smtp = new EmailSettingsService(settings, new ConfigurationBuilder().Build(), new EphemeralDataProtectionProvider());
        var value = new EmailDeliverySettings { Server = "smtp.example.org", FromEmail = "club@example.org", Username = "club", Password = "original" };
        await smtp.SaveAsync(value);
        value.Port = port;
        value.Security = security;
        value.Password = "invalid-replacement";
        await Assert.ThrowsAsync<InvalidOperationException>(() => smtp.SaveAsync(value));
        Assert.Equal("original", (await smtp.GetAsync()).Password);
    }

    [Theory]
    [InlineData("465", "not-a-real-password", true)]
    [InlineData("587", "not-a-real-password", true)]
    [InlineData("587", "", false)]
    [InlineData("0", "not-a-real-password", false)]
    public async Task ConfigurationStatusValidatesRequiredSettingsWithoutSendingMail(string port, string password, bool expected)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        database.Database.EnsureCreated();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailSettings:SmtpServer"] = "smtp.example.org", ["EmailSettings:SmtpPort"] = port,
            ["EmailSettings:FromEmail"] = "verein@example.org", ["EmailSettings:Username"] = "verein@example.org",
            ["EmailSettings:ToEmail"] = "test@example.org", ["EmailSettings:Password"] = password
        }).Build();
        var settings = new SiteSettingsService(database);
        using var http = new HttpClient();
        var service = new EmailService(configuration, settings, new EmailSettingsService(settings, configuration, new EphemeralDataProtectionProvider()), new GraphMailSender(http));
        var status = await service.GetConfigurationStatusAsync();
        Assert.Equal(expected, status.IsConfigured);
        Assert.DoesNotContain("not-a-real-password", status.Message);
    }
}
