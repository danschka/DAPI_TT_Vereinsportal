namespace TT_Website.Services;

public static class SafeUrls
{
    public static string? CardLinkOrNull(string? value)
    {
        var link = value?.Trim();
        if (string.IsNullOrEmpty(link) || link.Any(char.IsControl) || link.Contains('\\')) return null;
        if (link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal)) return link;
        return HttpOrNull(link);
    }

    public static string? HttpOrNull(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.UserInfo)
            ? uri.AbsoluteUri : null;

    public static bool IsMyTischtennis(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
        && (uri.IdnHost.Equals("www.mytischtennis.de", StringComparison.OrdinalIgnoreCase)
            || uri.IdnHost.Equals("mytischtennis.de", StringComparison.OrdinalIgnoreCase));
}
