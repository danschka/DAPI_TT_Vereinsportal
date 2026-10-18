using TT_Website.Services;

namespace TT_Website.Tests;

public class NewsTeaserTests
{
    [Fact]
    public void Create_RemovesSectionHeadingMarkersAndJoinsParagraphs()
    {
        Assert.Equal("Turnier Unser Bericht. Ergebnisse Alle Platzierungen.",
            NewsTeaser.Create("### Turnier\r\nUnser Bericht.\r\n\r\n### Ergebnisse\nAlle Platzierungen."));
    }

    [Fact]
    public void Create_TruncatesAfterRemovingHeadingMarkers()
    {
        Assert.Equal(new string('a', 137) + "...", NewsTeaser.Create("### " + new string('a', 150)));
    }

    [Fact]
    public void Create_PreservesHashesInsideText()
    {
        Assert.Equal("Bericht #1 über C#", NewsTeaser.Create("Bericht #1 über C#"));
    }
}
