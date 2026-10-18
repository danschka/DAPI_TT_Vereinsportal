using System.Net;
using TT_Website.Services;

namespace TT_Website.Tests;

public class UrlSecurityTests
{
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,test")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:password@example.com/")]
    public void UnsafeBrowserLinksAreRejected(string value) => Assert.Null(SafeUrls.HttpOrNull(value));

    [Theory]
    [InlineData("http://localhost/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://www.mytischtennis.de.evil.example/")]
    [InlineData("https://www.mytischtennis.de:8443/")]
    [InlineData("https://www.mytischtennis.de@evil.example/")]
    [InlineData("http://www.mytischtennis.de/")]
    public async Task ImportRejectsUntrustedDestinationsBeforeNetworkAccess(string value)
    {
        var network = new FakeNetwork(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(new MyTischtennisRequestHandler { InnerHandler = network });
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync(value));
        Assert.Equal(0, network.RequestCount);
    }

    [Fact]
    public async Task ImportRejectsRedirectToInternalAddress()
    {
        var network = new FakeNetwork(_ => new HttpResponseMessage(HttpStatusCode.Redirect)
        {
            Headers = { Location = new Uri("https://127.0.0.1/private") }
        });
        using var client = new HttpClient(new MyTischtennisRequestHandler { InnerHandler = network });
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("https://www.mytischtennis.de/news"));
        Assert.Equal(1, network.RequestCount);
    }

    [Fact]
    public async Task ImportFollowsValidatedRelativeRedirect()
    {
        var network = new FakeNetwork(request => request.RequestUri!.AbsolutePath == "/old"
            ? new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("/new", UriKind.Relative) } }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("content") });
        using var client = new HttpClient(new MyTischtennisRequestHandler { InnerHandler = network });
        Assert.Equal("content", await client.GetStringAsync("https://www.mytischtennis.de/old"));
        Assert.Equal(2, network.RequestCount);
    }

    [Fact]
    public async Task ImportStopsRedirectLoop()
    {
        var network = new FakeNetwork(_ => new HttpResponseMessage(HttpStatusCode.Redirect)
        {
            Headers = { Location = new Uri("/loop", UriKind.Relative) }
        });
        using var client = new HttpClient(new MyTischtennisRequestHandler { InnerHandler = network });
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://www.mytischtennis.de/loop"));
        Assert.Equal(6, network.RequestCount);
    }

    [Fact]
    public async Task ExternalNewsRejectsExecutableLinksAndImages()
    {
        var html = """
            <article><a href="javascript:alert('/news/unsafe')"><h2>Executable link must not be rendered</h2></a></article>
            <article><a href="https://evil.example/news/fake"><h2>Untrusted host must not be rendered</h2></a></article>
            <article><a href="/news/valid"><h2>This is a valid news article title</h2></a><img src="javascript:alert(1)"></article>
            """;
        using var client = new HttpClient(new FakeNetwork(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html) }));
        var items = await new MyTischtennisNewsService(client).GetLatestAsync();
        var article = Assert.Single(items);
        Assert.Equal("https://www.mytischtennis.de/news/valid", article.Url);
        Assert.Null(article.ImageUrl);
    }

    private sealed class FakeNetwork(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            var response = respond(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
