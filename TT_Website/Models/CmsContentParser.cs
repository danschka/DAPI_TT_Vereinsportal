using System.Text.Json;
using System.Text.Json.Serialization;

namespace TT_Website.Models;

public sealed record CmsContentBlock(string? Heading, string Text, string? ImagePath = null,
    string ImagePlacement = "above", int ImageWidth = 50, string? ImageAlt = null,
    string? ImageCaption = null, bool TextWithImage = false, int? TableId = null,
    string? CardUrl = null, int? ActionPageId = null, bool CardHidden = false)
{
    [JsonIgnore] public string? IllustrationSlug { get; init; }
    [JsonIgnore] public bool Inactive { get; init; }
    [JsonIgnore] public bool IsCard => ActionPageId.HasValue || CardUrl is not null;
    [JsonIgnore] public bool HasComponent => IsCard || HasImage || TableId.HasValue;
    [JsonIgnore] public bool StandaloneCard => IsCard && string.IsNullOrWhiteSpace(Heading) && string.IsNullOrWhiteSpace(Text);
    [JsonIgnore] public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);
    [JsonIgnore] public bool IsImage => !IsCard && HasImage && !TextWithImage;
}

public static class CmsContentParser
{
    private const string RichContentPrefix = ":::cms-v2\n";
    public static string NormalizePlacement(string? placement) => placement is "left" or "right" or "below" ? placement : "above";

    public static string Serialize(IEnumerable<CmsContentBlock> content)
    {
        var blocks = content.Where(block => block.HasComponent || !string.IsNullOrWhiteSpace(block.Heading) || !string.IsNullOrWhiteSpace(block.Text))
            .Select(Normalize).ToList();
        // Keep ordinary text pages compatible with the existing format.
        if (!blocks.Any(block => block.HasComponent))
            return string.Join("\n\n", blocks.Select(block => string.IsNullOrWhiteSpace(block.Heading)
                ? block.Text : $"### {block.Heading}\n{block.Text}"));
        return RichContentPrefix + JsonSerializer.Serialize(blocks);
    }

    private static CmsContentBlock Normalize(CmsContentBlock block) => block with
    {
        Heading = block.Heading?.Trim(), Text = block.Text?.Trim() ?? "",
        ImagePlacement = NormalizePlacement(block.ImagePlacement), ImageWidth = Math.Clamp(block.ImageWidth, 10, 100)
    };
    // Gemeinsames Speicherformat des Abschnitt-Editors: "### " für Überschriften,
    // ":::image" für ältere Bildblöcke; ältere Frage/Antwort-Texte bleiben lesbar.
    public static IReadOnlyList<CmsContentBlock> Parse(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return [];

        var normalizedContent = content.Replace("\r\n", "\n");
        if (normalizedContent.StartsWith(RichContentPrefix, StringComparison.Ordinal))
        {
            try
            {
                return (JsonSerializer.Deserialize<List<CmsContentBlock?>>(normalizedContent[RichContentPrefix.Length..]) ?? [])
                    .Where(block => block is not null).Select(block => Normalize(block!)).ToList();
            }
            catch (JsonException) { return [new CmsContentBlock(null, content)]; }
        }

        var lines = content.Replace("\r\n", "\n").Split('\n');

        if (!lines.Any(line => line.TrimStart().StartsWith("### ")
            || line.Trim().Equals(":::image", StringComparison.OrdinalIgnoreCase)))
        {
            return ParseLegacy(lines);
        }

        var blocks = new List<CmsContentBlock>();
        var heading = "";
        var textLines = new List<string>();

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd();

            if (line.Trim().Equals(":::image", StringComparison.OrdinalIgnoreCase))
            {
                AddTextBlock(blocks, heading, textLines);
                heading = "";
                textLines.Clear();

                var imageLines = new List<string>();
                while (++index < lines.Length && !lines[index].Trim().Equals(":::", StringComparison.Ordinal))
                    imageLines.Add(lines[index].Trim());

                var imagePath = imageLines.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                var caption = string.Join("\n", imageLines.Skip(1).Where(x => !string.IsNullOrWhiteSpace(x)));

                if (!string.IsNullOrWhiteSpace(imagePath))
                    blocks.Add(new CmsContentBlock(null, caption, imagePath));

                continue;
            }

            if (line.TrimStart().StartsWith("### "))
            {
                AddTextBlock(blocks, heading, textLines);
                heading = line.Trim()[4..].Trim();
                textLines.Clear();
                continue;
            }

            textLines.Add(line);
        }

        AddTextBlock(blocks, heading, textLines);
        return blocks;
    }

    private static IReadOnlyList<CmsContentBlock> ParseLegacy(IEnumerable<string> rawLines)
    {
        var lines = rawLines.Select(x => x.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var blocks = new List<CmsContentBlock>();
        var textBuffer = new List<string>();

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];

            if (line.EndsWith('?') && index + 1 < lines.Count)
            {
                AddTextBlock(blocks, "", textBuffer);
                textBuffer.Clear();
                blocks.Add(new CmsContentBlock(line, lines[++index]));
                continue;
            }

            var questionMarkIndex = line.IndexOf('?');
            if (questionMarkIndex >= 0 && questionMarkIndex < line.Length - 1)
            {
                AddTextBlock(blocks, "", textBuffer);
                textBuffer.Clear();
                blocks.Add(new CmsContentBlock(
                    line[..(questionMarkIndex + 1)].Trim(),
                    line[(questionMarkIndex + 1)..].Trim()));
                continue;
            }

            textBuffer.Add(line);
        }

        AddTextBlock(blocks, "", textBuffer);
        return blocks;
    }

    private static void AddTextBlock(List<CmsContentBlock> blocks, string heading, List<string> lines)
    {
        var text = string.Join("\n", lines).Trim();
        if (!string.IsNullOrWhiteSpace(heading) || !string.IsNullOrWhiteSpace(text))
            blocks.Add(new CmsContentBlock(string.IsNullOrWhiteSpace(heading) ? null : heading, text));
    }
}
