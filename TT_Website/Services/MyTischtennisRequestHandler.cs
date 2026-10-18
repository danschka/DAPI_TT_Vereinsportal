namespace TT_Website.Services;

// Automatic redirects are disabled on the inner handler so every destination is checked.
public sealed class MyTischtennisRequestHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Validate(request.RequestUri);
        var response = await base.SendAsync(request, cancellationToken);
        for (var redirects = 0; (int)response.StatusCode is 301 or 302 or 303 or 307 or 308; redirects++)
        {
            var location = response.Headers.Location;
            var previousUri = response.RequestMessage?.RequestUri ?? request.RequestUri!;
            response.Dispose();
            if (redirects >= 5 || location is null) throw new HttpRequestException("Zu viele oder ungültige Weiterleitungen beim Import.");
            var destination = new Uri(previousUri, location);
            Validate(destination);
            using var redirected = new HttpRequestMessage(HttpMethod.Get, destination);
            foreach (var header in request.Headers)
                redirected.Headers.TryAddWithoutValidation(header.Key, header.Value);
            response = await base.SendAsync(redirected, cancellationToken);
        }
        return response;
    }

    private static void Validate(Uri? uri)
    {
        if (uri is null || !SafeUrls.IsMyTischtennis(uri))
            throw new InvalidOperationException("Importe sind ausschließlich von https://www.mytischtennis.de erlaubt.");
    }
}
