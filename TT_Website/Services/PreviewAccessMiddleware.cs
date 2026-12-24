using Microsoft.AspNetCore.Authentication;
using System.Net;

namespace TT_Website.Services;

/// <summary>Temporary site-wide gate, including static assets and interactive connections.</summary>
public sealed class PreviewAccessMiddleware(RequestDelegate next)
{
    public const string Scheme = "PreviewAccess";

    public async Task InvokeAsync(HttpContext context, IConfiguration configuration)
    {
        if (!configuration.GetValue("PreviewAccess:Enabled", true))
        {
            await next(context);
            return;
        }

        // Neither the login screen nor protected content may be stored by shared caches.
        context.Response.Headers.CacheControl = "no-store, private";
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store, private";
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
            return Task.CompletedTask;
        });

        if (context.Request.Path == "/preview-login" || context.Request.Path == "/instagram/connect" || context.Request.Path == "/instagram/callback" ||
            (context.Request.Path == "/health/ready" &&
             context.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address)))
        {
            await next(context);
            return;
        }

        var authentication = await context.AuthenticateAsync(Scheme);
        if (authentication.Succeeded)
        {
            await next(context);
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            context.Response.Redirect(context.Request.PathBase + "/preview-login");
        else
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }
}
