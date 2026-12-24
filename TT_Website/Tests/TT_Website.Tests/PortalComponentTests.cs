using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TT_Website.Components.Shared;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class PortalComponentTests : BunitContext
{
    private static NewsPost Album(int count)
    {
        var post = new NewsPost { IsPublished=false, Title="Vereinsnews", Imported=true, Content="<script>🏓</script> https://example.org" };
        post.SetPhotos(Enumerable.Range(1,count).Select(i => new NewsPhoto { Path=$"/news-media/{i}", Alt=$"Bild {i}" }).ToList());
        return post;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(14)]
    public void AlbumPreservesOrderAndWrapsThroughAllPictures(int count)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var post=Album(count);
        var badge=Render<NewsBadge>(p=>p.Add(x=>x.Post,post));
        if (count==1) Assert.Empty(badge.FindAll(".photo-badge"));
        else Assert.Equal($"{count} Bilder",badge.Find(".photo-badge").GetAttribute("aria-label"));
        var article=Render<NewsArticle>(p=>p.Add(x=>x.Post,post));
        Assert.Empty(article.FindAll("script"));
        Assert.Equal("https://example.org/",article.Find(".caption-text a").GetAttribute("href"));
        var photos=article.FindAll(".news-picture img");
        Assert.Equal(count,photos.Count);
        for (int i=0;i<count;i++)
        {
            Assert.Equal($"Bild {i+1}",photos[i].GetAttribute("alt"));
            Assert.Equal(i==0 ? "eager" : "lazy",photos[i].GetAttribute("loading"));
        }
        article.FindAll(".news-picture button").Last().Click();
        Assert.Equal($"/news-media/{count}",article.Find("dialog img").GetAttribute("src"));
        article.Find("dialog").KeyDown("ArrowRight");
        Assert.Equal("/news-media/1",article.Find("dialog img").GetAttribute("src"));
        article.Find("dialog").KeyDown("ArrowLeft");
        Assert.Equal($"{count} / {count}",article.Find("dialog [aria-live]").TextContent.Trim());
    }

    [Fact]
    public void OldSingleImageAndTitleAreStillDisplayed()
    {
        var post=new NewsPost { Title="Alt", ImagePath="/uploads/news/old.jpg", Content="Text" };
        var article=Render<NewsArticle>(p=>p.Add(x=>x.Post,post));
        Assert.Equal(post.ImagePath,article.Find(".news-picture img").GetAttribute("src"));
        Assert.Empty(article.FindAll(".news-photos"));
    }

    [Fact]
    public void EditorReordersAndSavesTitleImageWithItsAltText()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(new NewsMedia(new DbContextOptionsBuilder<AppDbContext>().Options));
        var post=Album(3);
        bool saved=false;
        var editor=Render<NewsEditor>(p=>p.Add(x=>x.Post,post).Add(x=>x.Draft,true).Add(x=>x.Save,()=>saved=true));
        editor.FindAll(".photo-control")[2].QuerySelector("input[type=text],input:not([type])")!.Change("Finale");
        editor.FindAll(".photo-control")[2].QuerySelectorAll("button").Single(b=>b.TextContent=="Als Titelbild").Click();
        editor.FindAll(".photo-control")[1].QuerySelector("[aria-label='Nach hinten']")!.Click();
        editor.Find("button.btn-primary").Click();
        Assert.True(saved);
        Assert.Equal("/news-media/3",post.ImagePath);
        Assert.Equal(new[]{"Finale","Bild 2","Bild 1"},post.Photos.Select(p=>p.Alt));
        Assert.False(post.IsPublished);
    }
}
