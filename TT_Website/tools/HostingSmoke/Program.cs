using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using HtmlAgilityPack;
using TT_Website.Data;
using TT_Website.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using TT_Website.Services;
using Microsoft.Extensions.Configuration;

try
{
var repository = Directory.GetCurrentDirectory();
if (args.Contains("--verify-local"))
{
    var configuration = new ConfigurationBuilder().SetBasePath(repository).AddJsonFile("appsettings.json")
        .AddJsonFile("appsettings.Authentication.json").Build();
    var local = new SqliteConnectionStringBuilder(DatabaseSecurity.GetConnectionString(configuration, repository)) { Mode = SqliteOpenMode.ReadOnly, Pooling = false };
    DatabaseMaintenance.Verify(local.ToString());
    using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(local.ToString()).Options);
    DatabaseMaintenance.RequireCurrentSchema(database);
    var references = database.GalleryImages.Select(image => image.ImagePath).ToList()
        .Concat(database.Sponsors.Select(sponsor => sponsor.LogoPath).ToList())
        .Concat(database.NewsPosts.Select(post => post.ImagePath).ToList())
        .Concat(database.CalendarEvents.Select(item => item.ImagePath).ToList())
        .Concat(database.DownloadDocuments.Select(document => document.FilePath).ToList())
        .Where(path => !string.IsNullOrWhiteSpace(path) && path.StartsWith('/')).Distinct().ToList();
    var webRoot = Path.Combine(repository, "wwwroot");
    var actual = Directory.EnumerateFiles(webRoot, "*", SearchOption.AllDirectories)
        .Select(file => "/" + Path.GetRelativePath(webRoot, file).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
    var insensitive = actual.ToHashSet(StringComparer.OrdinalIgnoreCase);
    var wrongCase = references.Count(path => !actual.Contains(path!) && insensitive.Contains(path!));
    var missing = references.Count(path => !insensitive.Contains(path!));
    Console.WriteLine($"File reference audit: {references.Count} references, {wrongCase} case-only mismatches, {missing} already missing files.");
    if (wrongCase != 0) throw new Exception("Case-only path mismatches require correction before Linux transfer.");
    foreach (var role in new[] { "Admin", "Member" })
    {
        var password = Environment.GetEnvironmentVariable(role + "_CHECK");
        if (password is not null && !TT_Website.Program.PasswordsMatch(password, configuration[role + "Settings:PasswordHash"]))
            throw new Exception("Configured password verification failed.");
    }
    Console.WriteLine("Existing local SQLCipher database and schema verified read-only; configured password checks passed when supplied.");
    return;
}
var root = Path.Combine(repository, "artifacts", "smoke-data-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
if (args.Contains("--browser"))
{
    var publishedWebRoot = Path.Combine(repository, "artifacts", "security-publish", "wwwroot");
    foreach (var file in Directory.EnumerateFiles(publishedWebRoot, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(root, "wwwroot", Path.GetRelativePath(publishedWebRoot, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
}
var uploads = Path.Combine(root, "persistent", "uploads");
Directory.CreateDirectory(Path.Combine(uploads, "gallery"));
File.Copy(Path.Combine(repository, "appsettings.json"), Path.Combine(root, "appsettings.json"));
var adminPassword = Guid.NewGuid().ToString("N");
var memberPassword = Guid.NewGuid().ToString("N");
var secrets = Path.Combine(root, "test-secrets.json");
File.WriteAllText(secrets, JsonSerializer.Serialize(new
{
    AdminSettings = new { PasswordHash = new PasswordHasher<string>().HashPassword("shared", adminPassword) },
    MemberSettings = new { PasswordHash = new PasswordHasher<string>().HashPassword("shared", memberPassword) }
}));
using var rsa = RSA.Create(2048);
var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
var names = new SubjectAlternativeNameBuilder(); names.AddIpAddress(IPAddress.Loopback); names.AddDnsName("localhost");
request.CertificateExtensions.Add(names.Build());
using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
var pfxPassword = Guid.NewGuid().ToString("N");
var pfxPath = Path.Combine(root, "test-only.pfx");
File.WriteAllBytes(pfxPath, certificate.Export(X509ContentType.Pfx, pfxPassword));
var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
var testKeyFile = Path.Combine(root, "test-database.key");
File.WriteAllText(testKeyFile, key);
var dbPath = Path.Combine(root, "test.db");
var connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, Password = key, Pooling = false }.ToString();
int publishedId, draftId;
await using (var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options))
{
    await database.Database.OpenConnectionAsync();
    await database.Database.MigrateAsync();
    var fixture = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, EnvironmentName = "Development" });
    await new SiteSeedService(database).SeedAsync(fixture.Environment, fixture.Configuration);
    var testTeam = await database.Teams.Include(team => team.Rounds).FirstAsync();
    var tableData = JsonSerializer.Serialize(new[]
    {
        new[] { "Rang", "Mannschaft", "Spiele", "Punkte" },
        new[] { "1", "TSV 1883 Bogen", "10", "20:0" },
        new[] { "2", "Testmannschaft", "10", "18:2" }
    });
    testTeam.TableDataJson = tableData;
    testTeam.MyTischtennisLeagueUrl = null;
    testTeam.MyTischtennisStatisticsUrl = null;
    testTeam.MyTischtennisScheduleUrl = null;
    foreach (var round in testTeam.Rounds)
    {
        round.TableDataJson = tableData;
        round.MyTischtennisLeagueUrl = null;
        round.MyTischtennisStatisticsUrl = null;
        round.MyTischtennisScheduleUrl = null;
    }
    var preserved = await database.ContentPages.SingleAsync(page => page.Slug == "startseite");
    preserved.Title = "Production content must stay unchanged";
    database.GalleryGroups.AddRange(
        new GalleryGroup { Name = "Public", IsPublic = true, Images = [new GalleryGroupImage { GalleryImage = new GalleryImage { Title = "Public", ImagePath = "/uploads/gallery/public.png" } }] },
        new GalleryGroup { Name = "Private", IsPublic = false, Images = [new GalleryGroupImage { GalleryImage = new GalleryImage { Title = "Private", ImagePath = "/uploads/gallery/private.png" } }] });
    var published = new NewsPost { Title = "Published smoke", IsPublished = true };
    var draft = new NewsPost { Title = "Private draft smoke", IsPublished = false };
    database.NewsPosts.AddRange(published, draft);
    database.ContentPages.Add(new ContentPage
    {
        Title = "Bildlayout-Test", Slug = "bildlayout-test", ShowInNavigation = false, IsActive = true,
        Content = CmsContentParser.Serialize(new[] { "left", "right", "above", "below" }.Select(placement =>
            new CmsContentBlock("Bildposition " + placement, "Dieser Text bleibt unverändert lesbar.\n\nAuch weitere Absätze bleiben erhalten.",
                "/uploads/pages/layout-test.png", placement, 40, "Layout-Testbild", "Bildunterschrift", true)))
    });
    database.NewsPosts.AddRange(Enumerable.Range(1, 40).Select(index => new NewsPost
    {
        Title = $"Browser test news {index}", Content = "A test article for virtualized pagination.",
        CreatedAt = DateTime.Now.AddDays(-index), IsPublished = true
    }));
    await database.SaveChangesAsync();
    publishedId = published.Id; draftId = draft.Id;
}
foreach (var file in new[] { "public.png", "private.png" })
    File.WriteAllBytes(Path.Combine(uploads, "gallery", file), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jMsUAAAAASUVORK5CYII="));
Directory.CreateDirectory(Path.Combine(uploads, "pages"));
File.Copy(Path.Combine(uploads, "gallery", "public.png"), Path.Combine(uploads, "pages", "layout-test.png"));
var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
var httpListener = new TcpListener(IPAddress.Loopback, 0); httpListener.Start();
var httpPort = ((IPEndPoint)httpListener.LocalEndpoint).Port; httpListener.Stop();
var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = root };
start.ArgumentList.Add(Path.Combine(repository, "artifacts", "security-publish", "TT_Website.dll"));
foreach (var argument in new[] { "--contentRoot", root, "--urls", $"https://127.0.0.1:{port};http://127.0.0.1:{httpPort}", "--environment", "Production" }) start.ArgumentList.Add(argument);
start.Environment["ConnectionStrings__DefaultConnection"] = "Data Source=" + dbPath;
start.Environment.Remove("DatabaseSecurity__Key");
start.Environment["DatabaseSecurity__KeyFile"] = testKeyFile;
start.Environment["Hosting__SecretsFile"] = secrets;
start.Environment["Storage__UploadsPath"] = uploads;
start.Environment["DataProtection__KeysPath"] = Path.Combine(root, "persistent", "keys");
start.Environment["Kestrel__Certificates__Default__Path"] = pfxPath;
start.Environment["Kestrel__Certificates__Default__Password"] = pfxPassword;
start.Environment["Hosting__HttpsRedirectionEnabled"] = "true";
start.Environment["Logging__LogLevel__Default"] = "Warning";
start.Environment.Remove("Admin_CHECK"); start.Environment.Remove("Member_CHECK");
using var process = Process.Start(start)!;
var logs = new ConcurrentQueue<string>();
process.OutputDataReceived += (_, e) => { if (e.Data is not null) logs.Enqueue(e.Data); };
process.ErrorDataReceived += (_, e) => { if (e.Data is not null) logs.Enqueue(e.Data); };
process.BeginOutputReadLine(); process.BeginErrorReadLine();
HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false,
    ServerCertificateCustomValidationCallback = (_, presented, _, _) => presented?.Thumbprint == certificate.Thumbprint })
    { BaseAddress = new Uri($"https://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(40) };
using var anonymous = Client(); using var admin = Client(); using var member = Client();
var checks = 0;
void Assert(bool condition, string label) { if (!condition) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
async Task<HttpResponseMessage> Login(HttpClient client, string role, string password)
{
    var url = role == "Admin" ? "/admin/login" : "/mitglieder/login";
    var html = await client.GetStringAsync(url);
    var document = new HtmlDocument(); document.LoadHtml(html);
    var token = document.DocumentNode.SelectSingleNode("//input[@name='__RequestVerificationToken']")!.GetAttributeValue("value", "");
    return await client.PostAsync(role == "Admin" ? "/admin/auth/login" : "/mitglieder/auth/login", new FormUrlEncodedContent(new Dictionary<string, string> { ["password"] = password, ["__RequestVerificationToken"] = token }));
}
try
{
    for (var attempt = 0; attempt < 100; attempt++)
    {
        try { using var response = await anonymous.GetAsync("/mitglieder/login"); if (response.IsSuccessStatusCode) break; } catch (HttpRequestException) { }
        if (process.HasExited) throw new Exception("Application exited: " + string.Join("\n", logs));
        await Task.Delay(100);
    }
    var routes = typeof(TT_Website.Program).Assembly.GetTypes().SelectMany(type => type.GetCustomAttributes(typeof(RouteAttribute), false).Cast<RouteAttribute>())
        .Select(route => route.Template).Where(route => !route.Contains('{') && !route.StartsWith("/admin") && (!route.StartsWith("/mitglieder/") || route == "/mitglieder/login") && route != "/Error")
        .Distinct().ToList();
    using (var loopback = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
    {
        using var readiness = await loopback.GetAsync($"http://127.0.0.1:{httpPort}/health/ready");
        Assert(readiness.IsSuccessStatusCode, "Local HTTP readiness bypasses HTTPS redirect");
        using var normalHttp = await loopback.GetAsync($"http://127.0.0.1:{httpPort}/");
        Assert((int)normalHttp.StatusCode == 307 && normalHttp.Headers.Location!.Scheme == "https", "Production HTTP redirects to HTTPS");
    }
    foreach (var route in routes)
    {
        using var response = await anonymous.GetAsync(route);
        Assert(response.IsSuccessStatusCode, $"Public route {route}: {(int)response.StatusCode}");
    }
    using (var response = await anonymous.GetAsync("/admin")) Assert(response.StatusCode == HttpStatusCode.Redirect, "Anonymous admin access rejected");
    using (var response = await anonymous.GetAsync("/mitglieder/fotos")) Assert(response.StatusCode == HttpStatusCode.Redirect, "Anonymous members page rejected");
    using (var response = await anonymous.GetAsync("/mitglieder/dokumente")) Assert(response.StatusCode == HttpStatusCode.Redirect, "Anonymous members documents rejected");
    using (var response = await anonymous.GetAsync("/uploads/gallery/private.png")) Assert(response.StatusCode == HttpStatusCode.NotFound, "Anonymous private image rejected");
    using (var response = await anonymous.GetAsync("/uploads/gallery/public.png")) Assert(response.IsSuccessStatusCode && response.Headers.CacheControl!.NoStore, "Public image works without shared caching");
    using (var response = await anonymous.GetAsync($"/news/{draftId}")) Assert(!(await response.Content.ReadAsStringAsync()).Contains("Private draft smoke"), "Draft not visible by guessed ID");
    using (var response = await anonymous.GetAsync($"/news/{publishedId}")) Assert((await response.Content.ReadAsStringAsync()).Contains("Published smoke"), "Published detail accessible");
    using (var response = await anonymous.PostAsync("/admin/auth/login", new FormUrlEncodedContent(new Dictionary<string, string> { ["password"] = "invalid" }))) Assert(response.StatusCode == HttpStatusCode.BadRequest, "Missing CSRF token returns 400");
    using (var response = await Login(admin, "Admin", adminPassword))
    {
        Assert(response.StatusCode == HttpStatusCode.Redirect && response.Headers.Location!.ToString() == "/admin", "Configured admin login works");
        Assert(response.Headers.GetValues("Set-Cookie").Any(cookie => cookie.Contains("secure", StringComparison.OrdinalIgnoreCase) && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase)), "Production cookie Secure and HttpOnly");
    }
    using (var response = await admin.GetAsync("/admin")) Assert(response.IsSuccessStatusCode, "Authenticated admin dashboard works");
    var adminRoutes = typeof(TT_Website.Program).Assembly.GetTypes().SelectMany(type => type.GetCustomAttributes(typeof(RouteAttribute), false).Cast<RouteAttribute>())
        .Select(route => route.Template).Where(route => route.StartsWith("/admin/") && route != "/admin/login")
        .Select(route => route.Replace("{Id:int}", publishedId.ToString())).ToList();
    foreach (var route in adminRoutes)
    {
        using var allowed = await admin.GetAsync(route);
        Assert(allowed.IsSuccessStatusCode, "Authenticated admin route " + route);
        using var blocked = await anonymous.GetAsync(route);
        Assert(blocked.StatusCode == HttpStatusCode.Redirect, "Anonymous admin route blocked " + route);
    }
    await using (var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options))
    {
        Assert((await database.ContentPages.SingleAsync(page => page.Slug == "startseite")).Title == "Production content must stay unchanged", "Production startup does not reseed existing content");
        var slugs = await database.ContentPages.Where(page => page.IsActive).Select(page => page.Slug).ToListAsync();
        foreach (var slug in slugs)
        {
            using var response = await anonymous.GetAsync("/seite/" + Uri.EscapeDataString(slug));
            Assert(response.IsSuccessStatusCode, "CMS page " + slug);
        }
        var team = await database.Teams.FirstAsync();
        using var detail = await anonymous.GetAsync("/teams/" + team.Id);
        Assert(detail.IsSuccessStatusCode, "Team detail page");
        if (args.Contains("--browser"))
            await BrowserChecks.RunAsync(root, $"https://127.0.0.1:{port}", team.Id, Assert);
    }
    using (var response = await Login(member, "Member", memberPassword)) Assert(response.StatusCode == HttpStatusCode.Redirect && response.Headers.Location!.ToString() == "/mitglieder/fotos", "Configured member login works");
    using (var response = await member.GetAsync("/mitglieder/fotos")) Assert(response.IsSuccessStatusCode, "Authenticated members page works");
    using (var response = await member.GetAsync("/mitglieder/dokumente")) Assert(response.IsSuccessStatusCode, "Authenticated members documents work");
    using (var response = await member.GetAsync("/uploads/gallery/private.png")) Assert(response.IsSuccessStatusCode && response.Headers.CacheControl!.NoStore, "Member can read private image without caching");
    using (var response = await member.GetAsync("/admin")) Assert(response.StatusCode == HttpStatusCode.Redirect, "Member cannot enter admin area");
    using (var response = await Login(anonymous, "Admin", "admin123")) Assert(response.Headers.Location!.ToString().Contains("error=1"), "Old admin password rejected");
    using (var response = await Login(anonymous, "Member", "test")) Assert(response.Headers.Location!.ToString().Contains("error=1"), "Old member password rejected");
    using (var response = await Login(anonymous, "Member", "invalid")) Assert((int)response.StatusCode == 429, "Login rate limit enforced");
    process.Kill(entireProcessTree: true); process.WaitForExit();
    using (var restarted = Process.Start(start)!)
    {
        restarted.BeginOutputReadLine(); restarted.BeginErrorReadLine();
        try
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                try { using var response = await anonymous.GetAsync("/health/ready"); if (response.IsSuccessStatusCode) break; } catch (HttpRequestException) { }
                await Task.Delay(100);
            }
            using var responseAfterRestart = await admin.GetAsync("/admin");
            Assert(responseAfterRestart.IsSuccessStatusCode, "Session survives restart with persistent Data Protection keys");
        }
        finally { if (!restarted.HasExited) { restarted.Kill(entireProcessTree: true); restarted.WaitForExit(); } }
    }
    Console.WriteLine($"Completed {checks} HTTP checks on isolated encrypted database.");
}
catch
{
    Console.WriteLine(string.Join("\n", logs));
    throw;
}
finally
{
    if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(); }
    Directory.Delete(root, true);
}
}
catch (Exception exception)
{
    Console.Error.WriteLine("Hosting-Prüfung fehlgeschlagen: " + exception.Message);
    Environment.ExitCode = 1;
}
