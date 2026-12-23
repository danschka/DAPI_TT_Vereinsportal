using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace TT_Website.Services;

public sealed class TableTennisTvSettings
{
    public string PlatformUrl { get; set; } = "";
    public string CameraUrl { get; set; } = "";
    public string CameraFormat { get; set; } = "hls";
    public string DefaultSource { get; set; } = "platform";
}

public sealed class TableTennisTvService(SiteSettingsService settings)
{
    public const string SettingsKey = "table_tennis_tv";

    public async Task<TableTennisTvSettings> GetAsync()
    {
        var json = await settings.GetValueAsync(SettingsKey);
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<TableTennisTvSettings>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public async Task SaveAsync(TableTennisTvSettings value)
    {
        value.PlatformUrl = value.PlatformUrl.Trim();
        value.CameraUrl = value.CameraUrl.Trim();
        if (value.PlatformUrl.Length > 2048 || value.CameraUrl.Length > 2048)
            throw new InvalidOperationException("Die Stream-Adresse ist zu lang (maximal 2048 Zeichen).");
        if (value.PlatformUrl.Length > 0 && GetPlatformEmbed(value.PlatformUrl, "localhost") is null)
            throw new InvalidOperationException("Bitte einen YouTube-Videolink (auch /live/…) oder Twitch-Kanallink eingeben.");
        if (value.CameraUrl.Length > 0 && GetCameraUrl(value.CameraUrl) is null)
            throw new InvalidOperationException("Die Kamera benötigt eine HTTPS-Adresse ohne Benutzername oder Passwort. RTSP muss zuerst in HLS oder einen Web-Player umgewandelt werden.");
        if (value.CameraFormat is not ("hls" or "embed") || value.DefaultSource is not ("platform" or "camera"))
            throw new InvalidOperationException("Bitte ein gültiges Kameraformat und eine Startquelle wählen.");
        await settings.SetValueAsync(SettingsKey, JsonSerializer.Serialize(value));
    }

    public static string? GetCameraUrl(string? value) => TryHttps(value, out var uri) ? uri.AbsoluteUri : null;

    public static string? GetPlatformEmbed(string? value, string parentHost)
    {
        if (!TryHttps(value, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var query = QueryHelpers.ParseQuery(uri.Query);
        string? id = null;
        if (host is "youtu.be" or "www.youtu.be") id = segments.FirstOrDefault();
        else if (host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtube-nocookie.com" or "www.youtube-nocookie.com")
        {
            if (uri.AbsolutePath == "/watch") id = query["v"].FirstOrDefault();
            else if (segments.Length == 2 && segments[0] is "live" or "embed" or "shorts") id = segments[1];
        }
        if (id is not null)
            return Regex.IsMatch(id, "^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant)
                ? $"https://www.youtube-nocookie.com/embed/{id}?autoplay=0&playsinline=1" : null;

        if (host is "twitch.tv" or "www.twitch.tv" or "m.twitch.tv")
        {
            if (segments.Length == 1 && Regex.IsMatch(segments[0], "^[A-Za-z0-9_]{1,25}$", RegexOptions.CultureInvariant)
                && segments[0] is not ("directory" or "downloads" or "settings" or "videos"))
                return $"https://player.twitch.tv/?channel={Uri.EscapeDataString(segments[0])}&parent={Uri.EscapeDataString(parentHost)}&autoplay=false";
            if (segments.Length == 2 && segments[0] == "videos" && Regex.IsMatch(segments[1], "^[0-9]+$", RegexOptions.CultureInvariant))
                return $"https://player.twitch.tv/?video=v{segments[1]}&parent={Uri.EscapeDataString(parentHost)}&autoplay=false";
        }
        return null;
    }

    private static bool TryHttps(string? value, out Uri uri)
    {
        uri = null!;
        return Uri.TryCreate(value, UriKind.Absolute, out uri!) && uri.Scheme == "https"
            && string.IsNullOrEmpty(uri.UserInfo) && !string.IsNullOrEmpty(uri.Host);
    }
}
