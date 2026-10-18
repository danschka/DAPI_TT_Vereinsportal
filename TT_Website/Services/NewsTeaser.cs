using System.Text.RegularExpressions;

namespace TT_Website.Services;

public static class NewsTeaser
{
    // Klartext-Vorschau für Startseite und News-Liste; der gespeicherte Inhalt bleibt erhalten.
    public static string Create(string? content, int maxLength = 140)
    {
        var text = Regex.Replace(content ?? "", @"(?m)^\s{0,3}#{1,6}[ \t]+", "");
        text = Regex.Replace(text, @"\s+", " ").Trim();

        if (text.Length == 0)
            return "Mehr Informationen folgen in Kürze.";

        return text.Length <= maxLength ? text : $"{text[..(maxLength - 3)]}...";
    }
}
