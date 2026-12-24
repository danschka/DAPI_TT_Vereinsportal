using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TT_Website.Components.Shared;
using TT_Website.Data;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class GraphMailTests : BunitContext
{
    private const string Tenant = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Client = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private const string Secret = "dummy+&=test%123";
    private const string Recipient = "recipient@example.org";
    private const string Sender = "verein@example.org";
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly AppDbContext db;
    private readonly SiteSettingsService site;
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly EmailSettingsService settings;
    private readonly EmailService mail;
    private readonly FakeMicrosoft handler = new();
    private readonly HttpClient http;

    public GraphMailTests()
    {
        connection.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailSettings:ToEmail"] = Recipient
        }).Build();
        site = new SiteSettingsService(db);
        settings = new EmailSettingsService(site, config, protection);
        http = new HttpClient(handler);
        mail = new EmailService(config, site, settings, new GraphMailSender(http));
        Services.AddSingleton(settings);
        Services.AddSingleton(mail);
    }

    private static EmailDeliverySettings Graph() => new()
    {
        Provider = EmailProvider.MicrosoftGraph,
        Graph = new() { TenantId = Tenant, ClientId = Client, ClientSecret = Secret, Sender = Sender }
    };

    [Fact]
    public async Task LegacySmtpAndGraphCredentialsSurviveSwitchesAndSecretRotation()
    {
        var protector = protection.CreateProtector("TT_Website.SmtpSettings.v1");
        await site.SetValueAsync("smtp_configuration_protected", protector.Protect(
            """{"Server":"smtp.example.org","Username":"club","Password":"smtp-test","FromEmail":"club@example.org"}"""));
        Assert.Equal(EmailProvider.Smtp, (await settings.GetAsync()).Provider);
        await settings.SaveAsync(Graph());
        var stored = await site.GetValueAsync(EmailSettingsService.SettingsKey);
        Assert.DoesNotContain(Secret, stored!);
        Assert.DoesNotContain("smtp-test", stored!);
        var edit = await settings.GetAsync();
        edit.Provider = EmailProvider.Smtp;
        edit.Password = edit.Graph.ClientSecret = "";
        await settings.SaveAsync(edit);
        Assert.Equal("smtp-test", (await settings.GetAsync()).Password);
        edit.Provider = EmailProvider.MicrosoftGraph;
        await settings.SaveAsync(edit);
        Assert.Empty(edit.Graph.ClientSecret);
        Assert.Equal(Secret, (await settings.GetAsync()).Graph.ClientSecret);
        edit.Graph.ClientId = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveAsync(edit));
        Assert.Equal(Client, (await settings.GetAsync()).Graph.ClientId);
        edit.Graph.ClientSecret = "rotated";
        await settings.SaveAsync(edit);
        Assert.Equal("rotated", (await settings.GetAsync()).Graph.ClientSecret);
    }

    [Theory]
    [InlineData("bad-tenant", Client, Sender, Secret)]
    [InlineData(Tenant, "", Sender, Secret)]
    [InlineData(Tenant, Client, "a/b@example.org", Secret)]
    [InlineData(Tenant, Client, "not-an-address", Secret)]
    [InlineData(Tenant, Client, Sender, " ")]
    public async Task InvalidGraphInputsDoNotActivateProvider(string tenant, string client, string sender, string secret)
    {
        var input = Graph();
        input.Graph = new() { TenantId = tenant, ClientId = client, Sender = sender, ClientSecret = secret };
        await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveAsync(input));
        Assert.Empty(db.SiteSettings);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task EveryMessageUsesAppTokenSavedSenderAndConfiguredRecipient()
    {
        await settings.SaveAsync(Graph());
        await site.SetValueAsync(SiteSettingsService.MemberApplicationRecipientEmail, "ziel@example.org");
        Assert.True((await mail.GetConfigurationStatusAsync()).IsConfigured);
        Assert.Empty(handler.Calls);
        await mail.SendTestEmailAsync();
        await mail.SendMemberApplicationEmailAsync("Mia", "Müller", "mia@example.org", "123", new DateTime(2001, 1, 2), "Ort");
        await mail.SendMasterDataChangeEmailAsync("Frau", "Mia", "Müller", "mia@example.org", "123", "Ort", "Adresse", "Neue Straße");
        Assert.Equal(6, handler.Calls.Count);
        string[] subjects = ["Test-E-Mail", "Neue Mitgliedsanfrage", "Stammdatenänderung"];
        string[] texts = ["Adminbereich", "Mia Müller", "Neue Straße"];
        for (var i = 0; i < 3; i++)
        {
            var auth = handler.Calls[2*i];
            Assert.Equal($"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token", auth.Url);
            Assert.Null(auth.Authorization);
            var fields = QueryHelpers.ParseQuery(auth.Body);
            Assert.Equal(Client, fields["client_id"].ToString());
            Assert.Equal(Secret, fields["client_secret"].ToString());
            Assert.Equal("client_credentials", fields["grant_type"].ToString());
            Assert.Equal("https://graph.microsoft.com/.default", fields["scope"].ToString());
            var send = handler.Calls[2*i + 1];
            Assert.Equal("https://graph.microsoft.com/v1.0/users/verein%40example.org/sendMail", send.Url);
            Assert.Equal("Bearer example-token", send.Authorization);
            using var json = JsonDocument.Parse(send.Body);
            Assert.True(json.RootElement.GetProperty("saveToSentItems").GetBoolean());
            var message = json.RootElement.GetProperty("message");
            Assert.StartsWith(subjects[i], message.GetProperty("subject").GetString());
            Assert.Equal("Text", message.GetProperty("body").GetProperty("contentType").GetString());
            Assert.Contains(texts[i], message.GetProperty("body").GetProperty("content").GetString());
            var to = Assert.Single(message.GetProperty("toRecipients").EnumerateArray());
            Assert.Equal("ziel@example.org", to.GetProperty("emailAddress").GetProperty("address").GetString());
        }
    }

    [Theory]
    [InlineData(401, 202, "Client-Secret", 1)]
    [InlineData(200, 403, "Mail.Send", 2)]
    [InlineData(200, 404, "UPN", 2)]
    [InlineData(200, 429, "später", 2)]
    [InlineData(200, 500, "500", 2)]
    [InlineData(200, 200, "200", 2)]
    public async Task FailureIsSafeAndNeverRetriesOrFallsBack(int auth, int send, string hint, int calls)
    {
        await settings.SaveAsync(Graph());
        handler.AuthStatus = (HttpStatusCode)auth;
        handler.SendStatus = (HttpStatusCode)send;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(mail.SendTestEmailAsync);
        Assert.Contains(hint, error.Message);
        Assert.DoesNotContain(Secret, error.ToString());
        Assert.DoesNotContain("example-token", error.ToString());
        Assert.Equal(calls, handler.Calls.Count);
    }

    [Fact]
    public void AdminCanConfigureAndTestGraphWithoutRenderingTheSecret()
    {
        var form = Render<EmailSettingsForm>(p => p.Add(x => x.Recipient, Recipient));
        form.Find("#email-provider").Change("MicrosoftGraph");
        Assert.Empty(form.FindAll("#smtp-password"));
        form.Find("#graph-tenant").Change(Tenant);
        form.Find("#graph-client").Change(Client);
        form.Find("#graph-sender").Change(Sender);
        form.Find("#graph-secret").Change(Secret);
        Assert.False(form.Find("#graph-secret").HasAttribute("value"));
        form.Find(".btn-primary").Click();
        form.WaitForAssertion(() => Assert.Contains("jetzt Microsoft 365", form.Find("[role=status]").TextContent));
        Assert.Empty(handler.Calls);
        Assert.False(form.Find("#graph-secret").HasAttribute("value"));
        form.Find(".btn-outline-primary").Click();
        form.WaitForAssertion(() => Assert.Contains("angenommen", form.Find("[role=status]").TextContent));
        Assert.Equal(2, handler.Calls.Count);
        Assert.DoesNotContain("example-token", form.Markup);
    }

    private sealed class FakeMicrosoft : HttpMessageHandler
    {
        public HttpStatusCode AuthStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode SendStatus { get; set; } = HttpStatusCode.Accepted;
        public List<(string Url, string? Authorization, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            var uri = request.RequestUri!;
            Calls.Add((uri.AbsoluteUri, request.Headers.Authorization?.ToString(), await request.Content!.ReadAsStringAsync(token)));
            if (uri.Host == "login.microsoftonline.com" && AuthStatus == HttpStatusCode.OK)
                return new HttpResponseMessage(AuthStatus) { Content = JsonContent.Create(new { access_token = "example-token" }) };
            return new HttpResponseMessage(uri.Host == "login.microsoftonline.com" ? AuthStatus : SendStatus)
            {
                Content = new StringContent(Secret)
            };
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { http.Dispose(); db.Dispose(); connection.Dispose(); }
    }
}
