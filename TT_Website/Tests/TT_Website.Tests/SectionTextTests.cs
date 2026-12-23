using Bunit;
using TT_Website.Components.Shared;

namespace TT_Website.Tests;

public class SectionTextTests : BunitContext
{
    [Fact]
    public void RendersBulletLinesBetweenParagraphsAsOneList()
    {
        var component = Render<SectionText>(p => p.Add(x => x.Text,
            "Einleitung\r\n- Erster Punkt\r\n  • Zweiter Punkt\r\n* Dritter Punkt\r\nAbschluss"));

        Assert.Equal(2, component.FindAll("p").Count);
        Assert.Single(component.FindAll("ul"));
        Assert.Equal(new[] { "Erster Punkt", "Zweiter Punkt", "Dritter Punkt" },
            component.FindAll("li").Select(x => x.TextContent));
    }

    [Fact]
    public void PreservesPlainLinesAndEscapesHtml()
    {
        var component = Render<SectionText>(p => p.Add(x => x.Text,
            "Text\nWeitere Zeile\n\n- <script>alert(1)</script>\n-5 Grad"));

        Assert.Equal("Text\nWeitere Zeile", component.Find("p").TextContent);
        Assert.Empty(component.FindAll("script"));
        Assert.Equal("<script>alert(1)</script>", component.Find("li").TextContent);
        Assert.Equal("-5 Grad", component.FindAll("p")[1].TextContent);
    }
}
