using TT_Website.Models;

namespace TT_Website.Services;

public static class PageRoutes
{
    public static readonly string[] MenuOrder =
    [
        "news", "ueber-uns", "training", "jugendarbeit", "mannschaften-cms",
        "aktionen", "auszeichnungen", "tischtennis-tv", "webshop", "archiv"
    ];

    private static readonly Dictionary<string, string> FixedPages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/"] = "startseite",
        ["/training"] = "training",
        ["/news"] = "news",
        ["/kontakt"] = "kontakt",
        ["/downloads"] = "dokumente",
        ["/dokumente"] = "dokumente",
        ["/mitglied-werden"] = "aufnahmeerklaerung",
        ["/stammdatenaenderung"] = "stammdatenaenderung",
        ["/mitgliederentwicklung"] = "mitgliederentwicklung",
        ["/vereinsrangliste"] = "vereinsrangliste",
        ["/mannschaften"] = "mannschaftsuebersicht",
        ["/sponsors"] = "sponsoren",
        ["/gallery"] = "galerie",
        ["/archiv"] = "archiv",
        ["/links"] = "links",
        ["/impressum"] = "impressum",
        ["/datenschutz"] = "datenschutz"
    };

    public static string? SlugForPath(string path) =>
        FixedPages.GetValueOrDefault(path.Length > 1 ? path.TrimEnd('/') : path);

    public static string Url(ContentPage page) => SafeUrls.HttpOrNull(page.ExternalUrl)
        ?? (page.Slug == "mannschaften-cms" ? "/mannschaften" :
            FixedPages.FirstOrDefault(x => x.Value == page.Slug).Key ?? $"/seite/{page.Slug}");

    public static bool IsMenuParent(ContentPage page) => page.ParentId is null &&
        (MenuOrder.Contains(page.Slug) || (page.ShowInNavigation && page.Slug is not ("mitgliedschaft" or "dokumente")));
}
