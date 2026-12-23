using TT_Website.Models;

namespace TT_Website.Services;

public sealed record CompetitionLink(string Title, string Url, bool External, bool Inactive = false);

public static class CompetitionLinks
{
    private static readonly (string Slug, string Title, string Url)[] Standard =
    [
        ("mannschaftsuebersicht", "Mannschaften", "/mannschaften"),
        ("vereinsrangliste", "Vereinsrangliste", "/vereinsrangliste"),
        ("mytischtennis", "myTischtennis", "https://www.mytischtennis.de/"),
        ("click-tt", "clickTT", "https://www.bttv.de/click-tt"),
        ("nuscore", "NuScore", "https://ttde-apps.liga.nu/nuliga/nuscore-tt/welcome")
    ];

    public static bool IsStandard(string slug) => Standard.Any(x => x.Slug == slug);

    public static List<CompetitionLink> For(IEnumerable<ContentPage> pages, bool includeDrafts = false)
    {
        var available = pages.ToDictionary(x => x.Slug);
        var links = new List<CompetitionLink>();
        foreach (var (slug, title, url) in Standard)
        {
            if (!available.TryGetValue(slug, out var page) && slug != "nuscore") continue;
            var inactive = page is not null && !PageRoutes.IsPublic(page);
            if (!includeDrafts && inactive) continue;
            var target = SafeUrls.HttpOrNull(page?.ExternalUrl) ?? url;
            links.Add(new(title, target, target.StartsWith("https://") || target.StartsWith("http://"), inactive));
        }
        return links;
    }
}
