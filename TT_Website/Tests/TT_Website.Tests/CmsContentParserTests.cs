using TT_Website.Models;

namespace TT_Website.Tests;

public class CmsContentParserTests
{
    [Fact]
    public void ImageLayoutRoundTripPreservesTextOrderingAndImageOptions()
    {
        var blocks = new CmsContentBlock[]
        {
            new("Überschrift", "Absatz eins.\n\nAbsatz zwei mit ### und :::image.", "/uploads/pages/photo.png", "right", 35, "Unser Team", "Sommerfest", true),
            new(null, "", "/uploads/pages/banner.png", "above", 100, "Banner", "Bildunterschrift"),
            new("Danach", "Text nach dem Bild.")
        };
        Assert.Equal(blocks, CmsContentParser.Parse(CmsContentParser.Serialize(blocks)));
        Assert.False(blocks[0].IsImage);
        Assert.True(blocks[1].IsImage);
    }

    [Fact]
    public void ImageLayoutNormalizesInvalidSizesAndPositions()
    {
        var block = Assert.Single(CmsContentParser.Parse(CmsContentParser.Serialize([
            new CmsContentBlock(null, "Text", "/uploads/pages/photo.png", "bad;position:absolute", 500, TextWithImage: true)
        ])));
        Assert.Equal("above", block.ImagePlacement);
        Assert.Equal(100, block.ImageWidth);
    }

    [Fact]
    public void LegacyImagesSurviveResavingAlongsideText()
    {
        var original = CmsContentParser.Parse("### Vorher\nText\n:::image\n/uploads/pages/photo.png\nAlte Bildunterschrift\n:::\n### Danach\nWeiterer Text");
        Assert.Equal(original, CmsContentParser.Parse(CmsContentParser.Serialize(original)));
    }

    [Fact]
    public void Parse_ReturnsNoBlocks_ForEmptyContent()
    {
        Assert.Empty(CmsContentParser.Parse("   "));
    }

    [Fact]
    public void Parse_SeparatesStructuredSections()
    {
        var blocks = CmsContentParser.Parse("### Training\nDienstag und Freitag\n\n### Ort\nSporthalle Bogen");

        Assert.Collection(blocks,
            first => { Assert.Equal("Training", first.Heading); Assert.Contains("Dienstag", first.Text); },
            second => { Assert.Equal("Ort", second.Heading); Assert.Equal("Sporthalle Bogen", second.Text); });
    }

    [Fact]
    public void Parse_RecognizesLegacyQuestionAndAnswer()
    {
        var block = Assert.Single(CmsContentParser.Parse("Wann trainieren wir? Dienstag und Freitag"));

        Assert.Equal("Wann trainieren wir?", block.Heading);
        Assert.Equal("Dienstag und Freitag", block.Text);
    }

    [Fact]
    public void Parse_RecognizesLegacyImageBlocks()
    {
        var block = Assert.Single(CmsContentParser.Parse(":::image\n/uploads/gallery/test.jpg\nBildtext\n:::"));

        Assert.True(block.IsImage);
        Assert.Equal("/uploads/gallery/test.jpg", block.ImagePath);
        Assert.Equal("Bildtext", block.Text);
    }
}
