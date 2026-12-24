using TT_Website.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Threading.RateLimiting;
using TT_Website.Data;
using TT_Website.Services;

namespace TT_Website
{
    public class Program
    {
        public static void Main(string[] args)
        {
            // Einstieg: Dienste und Datenbank; danach Login, Zugriffsschutz und Seitenrouten.
            // Orientierung und offene Punkte zur Online-Schaltung: PROJEKTUEBERSICHT.md.
            var builder = WebApplication.CreateBuilder(args);
            builder.Configuration.AddJsonFile("appsettings.Authentication.json", optional: true, reloadOnChange: false);
            var secretsFile = builder.Configuration["Hosting:SecretsFile"];
            if (!string.IsNullOrWhiteSpace(secretsFile))
                builder.Configuration.AddJsonFile(secretsFile, optional: false, reloadOnChange: false);
            builder.Configuration.AddEnvironmentVariables().AddCommandLine(args);
            if (!builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(builder.Configuration["DatabaseSecurity:Key"]))
                throw new InvalidOperationException("Production benötigt den vorhandenen Schlüssel über DatabaseSecurity__KeyFile, keinen Inline-Schlüssel.");
            if (args.Contains("--encrypt-database"))
            {
                DatabaseSecurity.ExportEncrypted(builder.Configuration, builder.Environment.ContentRootPath);
                return;
            }
            var databaseConnectionString = DatabaseSecurity.GetConnectionString(builder.Configuration, builder.Environment.ContentRootPath);
            if (DatabaseMaintenance.Run(args, builder.Configuration, builder.Environment.ContentRootPath, databaseConnectionString)) return;
            foreach (var role in new[] { "Admin", "Member" })
                if (string.IsNullOrWhiteSpace(builder.Configuration[$"{role}Settings:PasswordHash"]))
                    throw new InvalidOperationException($"{role}-Passworthash fehlt in der geschützten Authentifizierungskonfiguration.");
            builder.Services.AddSingleton<UploadStorage>();
            var dataProtectionPath = Path.GetFullPath(builder.Configuration["DataProtection:KeysPath"] ?? ".secrets/data-protection", builder.Environment.ContentRootPath);
            if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["DataProtection:KeysPath"]))
                throw new InvalidOperationException("Persistenter DataProtection:KeysPath muss für Production konfiguriert sein.");
            if (WebFilePathValidator.IsWithin(builder.Environment.WebRootPath, dataProtectionPath)
                || WebFilePathValidator.IsWithin(UploadStorage.GetRoot(builder.Environment, builder.Configuration), dataProtectionPath))
                throw new InvalidOperationException("Data-Protection-Schlüssel dürfen nicht im Webverzeichnis liegen.");
            if (!string.IsNullOrWhiteSpace(secretsFile))
            {
                var secretPath = Path.GetFullPath(secretsFile, builder.Environment.ContentRootPath);
                if (WebFilePathValidator.IsWithin(builder.Environment.WebRootPath, secretPath)
                    || WebFilePathValidator.IsWithin(UploadStorage.GetRoot(builder.Environment, builder.Configuration), secretPath))
                    throw new InvalidOperationException("Geschützte Konfiguration darf nicht öffentlich bereitgestellt werden.");
            }
            builder.Services.AddDataProtection().SetApplicationName("TT-Bogen")
                .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;
                options.KnownIPNetworks.Clear(); options.KnownProxies.Clear();
                options.KnownProxies.Add(IPAddress.Loopback); options.KnownProxies.Add(IPAddress.IPv6Loopback);
            });
            if (!builder.Environment.IsDevelopment())
                builder.Services.AddHttpsRedirection(options => options.HttpsPort = 443);
            builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(databaseConnectionString));
            builder.Services.AddScoped<GalleryService>();
            builder.Services.AddScoped<GalleryAccessMiddleware>();
            builder.Services.AddScoped<DownloadService>();
            builder.Services.AddScoped<SponsorService>();
            builder.Services.AddScoped<MemberApplicationService>();
            builder.Services.AddScoped<EmailService>();
            builder.Services.AddScoped<IRequestDelivery>(sp => sp.GetRequiredService<EmailService>());
            builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>()
                .GetSection("Membership:Declarations").Get<MemberDeclarations>() ?? new MemberDeclarations());
            builder.Services.AddScoped<MemberRequests>();
            builder.Services.AddScoped<MemberOutbox>();
            builder.Services.AddHostedService<OutboxWorker>();
            builder.Services.AddScoped<EmailSettingsService>();
            builder.Services.AddHttpClient<GraphMailSender>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 128 * 1024;
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            }).RemoveAllLoggers();
            builder.Services.AddScoped<NewsService>();
            builder.Services.AddScoped<NewsMedia>();
            builder.Services.AddScoped<PortalAdmin>();
            builder.Services.AddSingleton<NoticeEvents>();
            builder.Services.AddScoped<Notifications>();
            builder.Services.AddScoped<DraftService>();
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddSingleton<InstagramGate>();
            builder.Services.AddScoped<InstagramSync>();
            builder.Services.AddScoped<InstagramApi>();
            builder.Services.AddHostedService<InstagramWorker>();
            builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
            builder.Services.AddHttpClient("instagram", c =>
            {
                c.Timeout = TimeSpan.FromSeconds(25);
                c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false
            }).RemoveAllLoggers();
            builder.Services.AddHttpClient("instagram-cdn")
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    ConnectCallback = InstagramApi.ConnectCdn,
                    AllowAutoRedirect = false, UseCookies = false, UseProxy = false
                }).RemoveAllLoggers();
            builder.Services.AddScoped<NewsArchiveService>();
            builder.Services.AddTransient<MyTischtennisRequestHandler>();
            builder.Services.AddSingleton<RemoteDocumentCache>();
            builder.Services.AddHttpClient<MyTischtennisImportService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 5 * 1024 * 1024;
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
                .AddHttpMessageHandler<MyTischtennisRequestHandler>();
            builder.Services.AddHttpClient<MyTischtennisNewsService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(12);
                client.MaxResponseContentBufferSize = 5 * 1024 * 1024;
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
                .AddHttpMessageHandler<MyTischtennisRequestHandler>();
            builder.Services.AddScoped<TeamService>();
            builder.Services.AddScoped<FileUploadService>();
            builder.Services.AddScoped<ContentPageService>();
            builder.Services.AddSingleton<PageNavigationChanges>();
            builder.Services.AddScoped<PageTableService>();
            builder.Services.AddScoped<SiteSettingsService>();
            builder.Services.AddScoped<TableTennisTvService>();
            builder.Services.AddScoped<SiteSeedService>();
            builder.Services.AddScoped<CalendarEventService>();
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.Cookie.Name = "TT_Website.Admin";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Strict;
                    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                    options.ExpireTimeSpan = TimeSpan.FromHours(2);
                    options.LoginPath = "/admin/login";
                    options.AccessDeniedPath = "/admin/login";
                    options.SlidingExpiration = true;
                    options.Events.OnRedirectToLogin = context =>
                    {
                        context.Response.Redirect(context.Request.Path.StartsWithSegments("/mitglieder")
                            ? "/mitglieder/login?returnUrl=" + Uri.EscapeDataString(context.Request.Path)
                            : context.RedirectUri);
                        return Task.CompletedTask;
                    };
                })
                .AddCookie(PreviewAccessMiddleware.Scheme, options =>
                {
                    options.Cookie.Name = "TT_Website.Preview";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Strict;
                    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                    options.ExpireTimeSpan = TimeSpan.FromHours(8);
                    options.SlidingExpiration = true;
                });

            builder.Services.AddAuthorization();
            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy("membership", context =>
                    RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
                options.AddPolicy("admin-login", context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 5,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
            });

            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

            var app = builder.Build();
            app.Services.GetRequiredService<UploadStorage>();

            using (var scope = app.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                DatabaseMaintenance.Verify(databaseConnectionString);
                if (app.Environment.IsDevelopment())
                {
                    dbContext.Database.Migrate();
                    if (builder.Configuration.GetValue("Database:SeedOnStartup", true))
                        scope.ServiceProvider.GetRequiredService<SiteSeedService>().SeedAsync(
                            app.Environment, builder.Configuration).GetAwaiter().GetResult();
                }
                else DatabaseMaintenance.RequireCurrentSchema(dbContext);
            }

            app.UseForwardedHeaders();
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error");
                if (builder.Configuration.GetValue("Hosting:HttpsRedirectionEnabled", true)) app.UseHsts();
            }

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            if (builder.Configuration.GetValue("Hosting:HttpsRedirectionEnabled", true))
                app.UseWhen(context => context.Request.Path != "/health/ready", branch => branch.UseHttpsRedirection());
            app.Use(async (context, next) =>
            {
                context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Response.Headers.XFrameOptions = "SAMEORIGIN";
                context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                await next();
            });

            app.Use(async (http,next) =>
            {
                if (http.Request.Path.StartsWithSegments("/instagram"))
                {
                    http.Response.Headers["Referrer-Policy"] = "no-referrer";
                    http.Response.Headers.CacheControl = "no-store";
                    http.Response.Headers["X-Frame-Options"] = "DENY";
                    http.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'";
                }
                await next();
            });
            app.UseAuthentication();
            app.UseMiddleware<PreviewAccessMiddleware>();
            app.Use(async (context, next) =>
            {
                if (context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Components.Endpoints.ComponentTypeMetadata>() is not null)
                {
                    var db = context.RequestServices.GetRequiredService<AppDbContext>();
                    var canPreview = PageRoutes.CanPreview(context.User);
                    if (canPreview) context.Response.Headers.CacheControl = "no-cache, no-store";
                    var visible = await db.ContentPages
                        .Where(p => canPreview || (p.IsActive && (p.Parent == null || p.Parent.IsActive)))
                        .Select(p => p.Slug).ToHashSetAsync(context.RequestAborted);
                    context.Items[typeof(PageRoutes)] = visible;
                    var slug = PageRoutes.SlugForPath(context.Request.Path.Value ?? "");
                    if (slug is not null && !visible.Contains(slug))
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                }
                await next();
            });
            app.UseAuthorization();
            app.UseRateLimiter();

            app.UseAntiforgery();

            app.MapGet("/preview-login", (HttpContext context, Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
            {
                var token = antiforgery.GetAndStoreTokens(context);
                string? encode(string? value) => System.Net.WebUtility.HtmlEncode(value);
                var error = context.Request.Query.ContainsKey("error") ? "<p role=\"alert\">Das Passwort ist nicht korrekt.</p>" : "";
                return Results.Content($$"""
                    <!doctype html><html lang="de"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Geschützter Zugang</title>
                    <style>body{font:18px system-ui;background:#f3f5f7;color:#172536;margin:0;display:grid;grid-template-columns:minmax(0,1fr);min-height:100svh;place-items:center;padding:1rem}main{background:white;padding:clamp(1.2rem,5vw,2rem);border-radius:1rem;width:min(100%,26rem);overflow-wrap:anywhere;box-shadow:0 12px 40px #061b3214}*{box-sizing:border-box}h1{font-size:clamp(1.45rem,6vw,2rem);margin-top:0}input,button{box-sizing:border-box;width:100%;padding:.8rem;margin-top:.6rem;font:inherit}button{background:#173e65;color:white;border:0;border-radius:.3rem}</style></head>
                    <body><main><h1>Geschützter Zugang</h1><p>Diese Website wird gerade vorbereitet. Bitte gib das Zugangspasswort ein.</p>{{error}}
                    <form method="post" action="{{encode(context.Request.PathBase + "/preview-login")}}">
                    <input type="hidden" name="{{encode(token.FormFieldName)}}" value="{{encode(token.RequestToken)}}">
                    <label for="password">Passwort</label><input id="password" type="password" name="password" autocomplete="current-password" maxlength="1024" required autofocus>
                    <button type="submit">Website öffnen</button></form></main></body></html>
                    """, "text/html; charset=utf-8");
            });

            app.MapPost("/preview-login", async (HttpContext context, IConfiguration configuration) =>
            {
                var form = await context.Request.ReadFormAsync();
                if (!PasswordsMatch(form["password"].ToString(), configuration["PreviewAccess:PasswordHash"]))
                    return Results.Redirect(context.Request.PathBase + "/preview-login?error=1");

                var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Preview")], PreviewAccessMiddleware.Scheme);
                await context.SignInAsync(PreviewAccessMiddleware.Scheme, new ClaimsPrincipal(identity),
                    new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });
                return Results.Redirect(context.Request.PathBase + "/");
            }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireRateLimiting("admin-login");

            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;

                if (path == "/mitglieder/login" && (context.User.IsInRole("Member") || context.User.IsInRole("Admin")))
                {
                    context.Response.Redirect("/mitglieder");
                    return;
                }

                if (path.StartsWithSegments("/admin") &&
                    !path.StartsWithSegments("/admin/login") &&
                    !path.StartsWithSegments("/admin/auth/login") &&
                    !context.User.IsInRole("Admin"))
                {
                    var returnUrl = context.Request.PathBase + context.Request.Path + context.Request.QueryString;
                    context.Response.Redirect($"/admin/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
                    return;
                }

                await next();
            });

            app.MapPost("/admin/auth/login", async (
                HttpContext context,
                IConfiguration configuration) =>
            {
                var form = await context.Request.ReadFormAsync();
                var password = form["password"].ToString();
                var returnUrl = GetSafeAdminReturnUrl(form["returnUrl"].ToString());
                var user = form["adminId"].ToString().Trim().ToLowerInvariant();
                var adminPassword = user.Length == 0 ? configuration["AdminSettings:PasswordHash"]
                    : System.Text.RegularExpressions.Regex.IsMatch(user, @"^[a-z0-9._-]{1,48}$")
                        ? configuration[$"AdminSettings:Users:{user}:PasswordHash"] : null;

                if (string.IsNullOrWhiteSpace(adminPassword) ||
                    !PasswordsMatch(password, adminPassword))
                {
                    return Results.Redirect($"/admin/login?error=1&returnUrl={Uri.EscapeDataString(returnUrl)}");
                }

                var claims = new List<Claim>
                {
                    new(ClaimTypes.Name, user.Length == 0 ? "Admin" : user),
                    new(ClaimTypes.NameIdentifier, user.Length == 0 ? "shared" : "user:" + user),
                    new(ClaimTypes.Role, "Admin")
                };

                var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                var principal = new ClaimsPrincipal(identity);

                await context.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    principal,
                    new AuthenticationProperties
                    {
                        IsPersistent = false,
                        AllowRefresh = true,
                        IssuedUtc = DateTimeOffset.UtcNow
                    });

                return Results.Redirect(returnUrl);
            }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireRateLimiting("admin-login");

            app.MapPost("/admin/auth/logout", async (
                HttpContext context) =>
            {
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Results.Redirect("/admin/login?loggedOut=1");
            }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireAuthorization();

            app.MapPost("/mitglieder/auth/login", async (HttpContext context, IConfiguration configuration) =>
            {
                var form = await context.Request.ReadFormAsync();
                var returnUrl = form["returnUrl"].ToString().TrimEnd('/').ToLowerInvariant();
                if (returnUrl is not ("/mitglieder" or "/mitglieder/fotos" or "/mitglieder/dokumente"))
                    returnUrl = "/";
                if (!PasswordsMatch(form["password"].ToString(), configuration["MemberSettings:PasswordHash"]))
                    return Results.Redirect("/mitglieder/login?error=1&returnUrl=" + Uri.EscapeDataString(returnUrl));

                var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "Mitglied"), new Claim(ClaimTypes.Role, "Member")],
                    CookieAuthenticationDefaults.AuthenticationScheme);
                await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
                return Results.LocalRedirect(returnUrl);
            }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireRateLimiting("admin-login");

            app.MapPost("/mitglieder/auth/logout", async (HttpContext context) =>
            {
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Results.Redirect("/");
            }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireAuthorization(policy => policy.RequireRole("Member"));

            // MapStaticAssets only knows files that existed while publishing.
            // Uploaded images and documents are created at runtime and therefore
            // also need the conventional static-file middleware.
            app.UseMiddleware<GalleryAccessMiddleware>();
            app.UseStaticFiles();
            app.MapGet("/health/ready", async (HttpContext context, AppDbContext database) =>
            {
                if (context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address)) return Results.NotFound();
                return await database.Database.CanConnectAsync(context.RequestAborted)
                    ? Results.Ok(new { status = "ready" }) : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            });
            app.MapGet("/news-media/{id}/{size?}", NewsMedia.Serve);
            app.MapPost("/stammdatenaenderung/eingang", MemberRequests.Submit)
                .AddEndpointFilter<ValidateAntiforgeryFilter>().RequireRateLimiting("membership")
                .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(65536));
            app.MapInstagram();
            app.MapStaticAssets();
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode();

            app.Run();
        }

        public static bool PasswordsMatch(string submittedPassword, string? configuredPassword)
        {
            if (string.IsNullOrWhiteSpace(configuredPassword) || submittedPassword.Length > 1024) return false;
            try
            {
                return new PasswordHasher<string>().VerifyHashedPassword("shared", configuredPassword, submittedPassword)
                    != PasswordVerificationResult.Failed;
            }
            catch (FormatException) { return false; }
        }

        private static string GetSafeAdminReturnUrl(string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl) ||
                !returnUrl.StartsWith("/", StringComparison.Ordinal) ||
                returnUrl.StartsWith("//", StringComparison.Ordinal) ||
                !returnUrl.StartsWith("/admin", StringComparison.OrdinalIgnoreCase) ||
                returnUrl.StartsWith("/admin/auth", StringComparison.OrdinalIgnoreCase) ||
                returnUrl.StartsWith("/admin/login", StringComparison.OrdinalIgnoreCase))
            {
                return "/admin";
            }

            return returnUrl;
        }
    }
}
