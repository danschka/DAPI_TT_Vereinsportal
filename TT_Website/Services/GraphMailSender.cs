using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TT_Website.Services;

public sealed class GraphMailSender(HttpClient client)
{
    public async Task SendAsync(GraphConfiguration app, string recipient, string subject, string body, CancellationToken ct = default)
    {
        try
        {
            var token = await GetAccessTokenAsync(app, ct);
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(app.Sender)}/sendMail");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = JsonContent.Create(new
            {
                message = new
                {
                    subject,
                    body = new { contentType = "Text", content = body },
                    toRecipients = new[] { new { emailAddress = new { address = recipient } } }
                },
                saveToSentItems = true
            });
            using var result = await client.SendAsync(request, ct);
            if (result.StatusCode != HttpStatusCode.Accepted)
                throw new InvalidOperationException(result.StatusCode switch
                {
                    HttpStatusCode.Forbidden => "Microsoft Graph verweigert den Versand (403). Bitte Application Mail.Send und den Postfachbereich in Exchange Online prüfen.",
                    HttpStatusCode.NotFound or HttpStatusCode.BadRequest => "Microsoft Graph konnte die Nachricht nicht verarbeiten. Bitte Absenderpostfach (UPN) und Zieladresse prüfen.",
                    HttpStatusCode.Unauthorized => "Microsoft Graph hat das Zugriffstoken abgelehnt. Bitte Mandant und App-Registrierung prüfen.",
                    HttpStatusCode.TooManyRequests => "Microsoft Graph begrenzt die Anfragen. Bitte später erneut versuchen.",
                    _ => $"Microsoft Graph hat den Versand nicht bestätigt (HTTP {(int)result.StatusCode})."
                });
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException("Zeitüberschreitung bei Microsoft 365. Vor erneutem Versand die gesendeten Elemente prüfen.");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Verbindung zu Microsoft 365 fehlgeschlagen. Bitte die HTTPS-Verbindung prüfen.");
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            throw new InvalidOperationException("Ungültige Antwort bei der Microsoft-Anmeldung.");
        }
    }

    private async Task<string> GetAccessTokenAsync(GraphConfiguration app, CancellationToken ct)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["scope"] = "https://graph.microsoft.com/.default",
            ["client_id"] = app.ClientId,
            ["client_secret"] = app.ClientSecret
        });
        var endpoint = $"https://login.microsoftonline.com/{Guid.Parse(app.TenantId):D}/oauth2/v2.0/token";
        using var response = await client.PostAsync(endpoint, form, ct);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized
                ? "Microsoft-Anmeldung fehlgeschlagen. Bitte Tenant-ID, Client-ID, Wert und Ablaufdatum des Client-Secrets prüfen."
                : $"Microsoft-Anmeldung derzeit nicht möglich (HTTP {(int)response.StatusCode}).");

        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (string.IsNullOrWhiteSpace(result?.AccessToken) || result.AccessToken.Any(char.IsWhiteSpace))
            throw new InvalidOperationException("Microsoft hat kein gültiges Zugriffstoken zurückgegeben.");
        return result.AccessToken;
    }

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string? AccessToken);
}
