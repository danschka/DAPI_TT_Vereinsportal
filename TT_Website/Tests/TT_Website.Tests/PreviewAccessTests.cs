using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using TT_Website.Services;

namespace TT_Website.Tests;

public class PreviewAccessTests
{
    [Theory]
    [InlineData("/", "GET", 302)]
    [InlineData("/uploads/documents/private.pdf", "GET", 302)]
    [InlineData("/admin/login", "GET", 302)]
    [InlineData("/_blazor", "POST", 401)]
    [InlineData("/mitglieder/auth/login", "POST", 401)]
    [InlineData("/health/ready", "GET", 302)]
    public async Task AnonymousRequestsCannotReachSite(string path, string method, int status)
    {
        using var services = CreateServices();
        var context = CreateContext(services, path, method);
        var called = false;
        await new PreviewAccessMiddleware(_ => { called = true; return Task.CompletedTask; })
            .InvokeAsync(context, Configuration());
        Assert.False(called);
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal("no-store, private", context.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task PreviewCookieUnlocksSiteWithoutGrantingAdminRole()
    {
        using var services = CreateServices();
        var login = CreateContext(services, "/preview-login", "POST");
        await login.SignInAsync(PreviewAccessMiddleware.Scheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Preview")], PreviewAccessMiddleware.Scheme)));
        var cookie = login.Response.Headers.SetCookie.ToString().Split(';')[0];
        using var scope = services.CreateScope();
        var request = CreateContext(scope.ServiceProvider, "/uploads/documents/test.pdf", "GET");
        request.Request.Headers.Cookie = cookie;
        var called = false;
        await new PreviewAccessMiddleware(_ => { called = true; return Task.CompletedTask; })
            .InvokeAsync(request, Configuration());
        Assert.True(called);
        Assert.False(request.User.IsInRole("Admin"));
    }

    [Theory]
    [InlineData("/preview-login", true)]
    [InlineData("/", false)]
    public async Task LoginAndDisabledGateAllowRequests(string path, bool enabled)
    {
        var called = false;
        await new PreviewAccessMiddleware(_ => { called = true; return Task.CompletedTask; })
            .InvokeAsync(new DefaultHttpContext { Request = { Path = path } }, Configuration(enabled));
        Assert.True(called);
    }

    private static IConfiguration Configuration(bool enabled = true) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["PreviewAccess:Enabled"] = enabled.ToString() }).Build();

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication().AddCookie(PreviewAccessMiddleware.Scheme);
        return services.BuildServiceProvider();
    }

    private static DefaultHttpContext CreateContext(IServiceProvider services, string path, string method) =>
        new() { RequestServices = services, Request = { Path = path, Method = method } };
}
