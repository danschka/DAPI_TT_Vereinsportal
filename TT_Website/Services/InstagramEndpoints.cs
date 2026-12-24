using System.Security.Cryptography;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;

namespace TT_Website.Services;

public static class InstagramEndpoints
{
    private const string Cookie = "__Host-IG-Connect";
    public static void MapInstagram(this WebApplication app)
    {
        app.MapGet("/instagram/connect", (HttpContext http, IAntiforgery anti, InstagramApi api) =>
        {
            if (!api.Configured || !http.Request.IsHttps) return Results.NotFound();
            var csrf=anti.GetAndStoreTokens(http);
            return Results.Content($$"""
                <!doctype html><html lang="de"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <title>Instagram verbinden</title>
                <main style="font:18px/1.5 system-ui;color:#123957;max-width:32rem;margin:10vh auto;padding:1rem">
                <h1>Instagram verbinden</h1><p>TSV 1883 Bogen Tischtennis möchte eigene Beiträge lesen, um News zur Freigabe vorzubereiten. Die Anmeldung erfolgt nur bei Instagram.</p>
                <form method="post" action="/instagram/connect">
                <input type="hidden" name="{{csrf.FormFieldName}}" value="{{csrf.RequestToken}}">
                <input type="hidden" id="invite" name="invite">
                <button style="padding:1rem;color:white;background:#075d9a;border:none;border-radius:6px" disabled>Weiter zu Instagram</button></form>
                <script>const key=location.hash.slice(1);history.replaceState(null,'',location.pathname);
                if (/^[a-f0-9]{64}$/.test(key)){document.querySelector('#invite').value=key;document.querySelector('button').disabled=false;}</script></main></html>
                ""","text/html; charset=utf-8");
        });
        app.MapPost("/instagram/connect",async (HttpContext http,InstagramSync sync) =>
        {
            if (!http.Request.IsHttps) return Results.NotFound();
            var form=await http.Request.ReadFormAsync();
            var key=form["invite"].ToString();
            if (key.Length!=64) return Results.BadRequest();
            var cookie=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var url=await sync.Begin(key,cookie);
            if (!url.StartsWith("https://www.instagram.com/oauth/authorize?",StringComparison.Ordinal)) return Results.Text(url);
            http.Response.Cookies.Append(Cookie,cookie,new CookieOptions { HttpOnly=true, Secure=true,
                Path="/",SameSite=SameSiteMode.Lax,MaxAge=TimeSpan.FromMinutes(15),IsEssential=true });
            return Results.Redirect(url);
        }).AddEndpointFilter<ValidateAntiforgeryFilter>().RequireRateLimiting("admin-login");

        app.MapGet("/instagram/callback",async (HttpContext http,InstagramSync sync) =>
        {
            if (!http.Request.IsHttps) return Results.NotFound();
            var cookie=http.Request.Cookies[Cookie] ?? "";
            http.Response.Cookies.Delete(Cookie,new CookieOptions { Secure=true,Path="/" });
            var query=http.Request.Query;
            var text=await sync.Callback(query["state"].ToString(),cookie,query["code"].ToString(),http.RequestAborted);
            return Results.Text(text);
        }).RequireRateLimiting("admin-login");
    }
}

public sealed class InstagramWorker(IServiceScopeFactory scopes,ILogger<InstagramWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextClean=DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<InstagramSync>().Run(automatic:true,ct:stoppingToken);
                if (DateTime.UtcNow>=nextClean)
                {
                    nextClean=DateTime.UtcNow.AddHours(12);
                    await scope.ServiceProvider.GetRequiredService<NewsMedia>().Clean(stoppingToken);
                }
            }
            catch when (!stoppingToken.IsCancellationRequested) { log.LogWarning("Instagram-Wartung derzeit nicht möglich."); }
            await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);
        }
    }
}
