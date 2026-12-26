using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using TT_Website.Models;

namespace TT_Website.Services;

public static class InstagramText
{
    public static string WithoutTags(string input) => Regex.Replace(input, @"(?<!\S)#[\p{L}\p{N}\p{M}_]+", "").Trim();
    public static string Title(string text, DateTime date)
    {
        foreach (var line in text.Split('\n'))
        {
            var clean = Regex.Replace(WithoutTags(Regex.Replace(line, @"https?://\S+|www\.\S+", "", RegexOptions.IgnoreCase)), @"\s+", " ").Trim();
            if (!clean.Any(char.IsLetterOrDigit)) continue;
            var first = Regex.Split(clean, @"(?<=[.!?])\s+")[0];
            if (first.Length <= 120) return first;
            int cut = first.LastIndexOf(' ',119);
            if (cut < 55) cut = char.IsHighSurrogate(first[118]) ? 118 : 119;
            return first[..cut] + "…";
        }
        return $"Neues vom TSV Bogen – {date:dd.MM.yyyy}";
    }
}

public record IgToken(string Value, int? Seconds);
public record IgProfile(string Id, string Username, string? Picture, string BusinessId, string SystemUserId);
public record IgPost(string Id, string Type, string Caption, DateTime Posted, string Permalink, string? Image, string? Product);
public sealed class InstagramError(string message) : Exception(message);

public sealed class InstagramApi(IConfiguration config, IHttpClientFactory clients, NewsMedia media)
{
    public const string Limited = "Instagram-Anfragelimit erreicht. Bitte später erneut prüfen.";
    public const string Renew = "Die Instagram-Verbindung muss erneuert werden.";
    public const string Denied = "Meta verweigert den Zugriff. Freigabe und Berechtigungen im Business-Portfolio prüfen.";
    public const string MissingAccount = "Bitte den vorgesehenen Vereinsaccount im richtigen Business-Portfolio freigeben.";
    public const string Failed = "Die Prüfung konnte nicht abgeschlossen werden.";
    internal string? DefaultAppId => config["Instagram:AppId"];
    internal string? DefaultConfigId => config["Instagram:ConfigId"];
    internal string? DefaultSecret => config["Instagram:AppSecret"];
    private string Version => config["Instagram:Version"] ?? "v27.0";
    public string Redirect => config["Instagram:RedirectUri"] ?? "https://tischtennis-bogen.de/instagram/callback";
    public string Expected => config["Instagram:Username"] ?? "tischtennis1883bogen";
    public bool ValidEndpoint => Regex.IsMatch(Version, @"^v[0-9]{1,2}\.[0-9]\z") && Uri.TryCreate(Redirect, UriKind.Absolute, out var u)
        && u.Scheme == "https" && u.UserInfo == "" && u.PathAndQuery == "/instagram/callback" && u.Fragment == "";
    private string Graph => $"https://graph.facebook.com/{Version}/";
    public const string Login = "https://www.facebook.com/dialog/oauth";
    private const string Fields = "id,caption,media_type,media_product_type,media_url,thumbnail_url,permalink,timestamp";
    internal string Authorize(string state, string appId, string configId) => QueryHelpers.AddQueryString(Login,
        new Dictionary<string,string?> { ["client_id"]=appId, ["redirect_uri"]=Redirect, ["config_id"]=configId,
            ["response_type"]="code",["state"]=state,["prompt"]="login" });

    private async Task<JsonElement> Request(string path, Dictionary<string,string?> fields, CancellationToken ct,
        string? token = null, bool post = false)
    {
        using var client = clients.CreateClient("instagram");
        var url = Graph + path;
        using var req = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, post ? url : QueryHelpers.AddQueryString(url, fields));
        if (post) req.Content = new FormUrlEncodedContent(fields!);
        if (token != null) req.Headers.Authorization = new("Bearer", token);
        using var response = await client.SendAsync(req, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new InstagramError(Limited);
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!response.IsSuccessStatusCode || data.TryGetProperty("error", out _))
        {
            var code = data.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object ? Field(error,"code") : "";
            throw new InstagramError(code switch
            {
                "190" or "102" => Renew, "4" or "17" or "32" or "613" => Limited,
                "10" or "200" => Denied,
                "100" => "Meta hat die Anfrage abgelehnt. App-ID, Konfiguration und Weiterleitungsadresse prüfen.",
                _ => "Instagram-Anfrage fehlgeschlagen. Berechtigung und Verbindung prüfen."
            });
        }
        return data;
    }
    private static string? Field(JsonElement obj,string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number ? v.ToString() : null;
    private static string Required(JsonElement obj,string name) =>
        Field(obj,name) is {Length:>0} value ? value : throw new InstagramError("Unvollständige Instagram-Antwort.");
    private static string Id(string value) => Regex.IsMatch(value, @"^[0-9]{1,40}$") ? value : throw new InstagramError(Failed);

    private static IgToken Token(JsonElement data, int? fallbackSeconds = null)
    {
        var lifetime = fallbackSeconds;
        if (data.TryGetProperty("expires_in", out var expires))
        {
            if (!int.TryParse(expires.ToString(), out var seconds) || seconds < 0) throw new InstagramError(Renew);
            lifetime = seconds == 0 ? null : seconds;
        }
        return new(Required(data,"access_token"), lifetime);
    }

    internal async Task<IgToken> Exchange(string code, string appId, string secret, CancellationToken ct)
    {
        return Token(await Request("oauth/access_token", new() {
            ["client_id"]=appId, ["client_secret"]=secret, ["redirect_uri"]=Redirect, ["code"]=code
        },ct));
    }

    internal async Task<IgToken> Refresh(string token, string secret, string business, string systemUser, CancellationToken ct)
    {
        var proof = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(token));
        var response = await Request(Id(business)+"/system_user_access_tokens", new() {
            ["appsecret_proof"]=Convert.ToHexStringLower(proof), ["system_user_id"]=Id(systemUser),
            ["set_token_expires_in_60_days"]="true"
        }, ct, token, post:true);
        return Token(response, 60 * 86400);
    }

    internal async Task<IgProfile> Profile(string token, string expected, CancellationToken ct)
    {
        var me = await Request("me", new() { ["fields"]="id,client_business_id" }, ct, token);
        var business = Id(Required(me,"client_business_id"));
        var systemUser = Id(Required(me,"id"));
        await foreach (var account in Pages("me/assigned_instagram_accounts", "id,username", token, ct))
        {
            if (!string.Equals(Field(account,"username"),expected,StringComparison.OrdinalIgnoreCase)) continue;
            var id = Id(Required(account,"id"));
            string? picture = null;
            try
            {
                var profile = await Request(id, new() { ["fields"]="profile_picture_url" }, ct, token);
                picture = Field(profile,"profile_picture_url");
            }
            catch (InstagramError ex) when (ex.Message != Renew && ex.Message != Limited) { }
            return new(id,Required(account,"username"),picture,business,systemUser);
        }
        throw new InstagramError(MissingAccount);
    }

    private async IAsyncEnumerable<JsonElement> Pages(string edge, string fields, string token, [EnumeratorCancellation] CancellationToken ct, DateTime? since = null)
    {
        var args = new Dictionary<string,string?> { ["fields"]=fields,["limit"]="50" };
        if (since.HasValue)
            args["since"] = new DateTimeOffset(DateTime.SpecifyKind(since.Value, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString();
        var seen = new HashSet<string>();
        while (true)
        {
            var page = await Request(edge,args,ct,token);
            foreach (var item in page.GetProperty("data").EnumerateArray()) yield return item;
            if (!page.TryGetProperty("paging",out var paging) || paging.ValueKind==JsonValueKind.Null || string.IsNullOrEmpty(Field(paging,"next"))) yield break;
            // Rebuild every request against the configured Graph host. Never follow supplied URLs.
            var cursor = Required(paging.GetProperty("cursors"),"after");
            if (!seen.Add(cursor)) throw new InstagramError("Fehler in der Instagram-Paginierung.");
            args["after"]=cursor;
        }
    }

    private static IgPost Parse(JsonElement obj)
    {
        var link = Required(obj,"permalink");
        if (!DraftService.ValidSource(link) || !DateTimeOffset.TryParse(Required(obj,"timestamp"),out var date))
            throw new InstagramError("Ungültige Instagram-Mediendaten.");
        var kind = Required(obj,"media_type");
        return new(Id(Required(obj,"id")),kind,Field(obj,"caption") ?? "",date.UtcDateTime,link,
            Field(obj,kind=="VIDEO"?"thumbnail_url":"media_url"),Field(obj,"media_product_type"));
    }

    public async IAsyncEnumerable<IgPost> Posts(string account,string token,DateTime since,[EnumeratorCancellation]CancellationToken ct)
    {
        await foreach (var obj in Pages(Id(account)+"/media",Fields,token,ct,since))
            if (Field(obj,"media_product_type")!="STORY") yield return Parse(obj);
    }
    public async Task<IgPost> Retry(string id,string token,CancellationToken ct) =>
        Parse(await Request(Id(id),new(){["fields"]=Fields},ct,token));

    public async Task<NewsPost> CreateDraft(IgPost post, InstagramConnection settings,string token,CancellationToken ct)
    {
        var date = PortalTime.Berlin(post.Posted);
        var news = new NewsPost { IsPublished=false, Imported=true, CreatedAt=date,
            Title=InstagramText.Title(post.Caption,date), Source=settings.Link ? post.Permalink : null,
            VideoSource=post.Type=="VIDEO" ? post.Permalink : null, Content=settings.Hashtags ? post.Caption : InstagramText.WithoutTags(post.Caption) };
        List<NewsPhoto> photos = [];
        async Task Add(string? url, string kind)
        {
            if (kind == "VIDEO")
            {
                news.VideoSource=post.Permalink;
                if (string.IsNullOrWhiteSpace(url)) return;
            }
            if (kind is not ("IMAGE" or "VIDEO") || string.IsNullOrWhiteSpace(url)) throw new InstagramError("Bild fehlt.");
            photos.Add(new() { Path=await Download(url,ct), Alt=$"{news.Title} – Bild {photos.Count+1}", Video=kind=="VIDEO" });
        }
        if (post.Type=="CAROUSEL_ALBUM")
        {
            var children = 0;
            await foreach (var child in Pages(Id(post.Id)+"/children","id,media_type,media_url,thumbnail_url",token,ct))
            {
                var kind = Required(child,"media_type");
                await Add(Field(child,kind=="VIDEO"?"thumbnail_url":"media_url"),kind);
                children++;
            }
            if (children==0) throw new InstagramError("Karussell noch nicht verfügbar.");
        }
        else await Add(post.Image, post.Type);
        news.SetPhotos(photos);
        if (photos.Count == 0 && string.IsNullOrWhiteSpace(news.Content)) news.Content = news.Title;
        return news;
    }

    public static bool AllowedCdn(Uri uri) => uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
        (uri.IdnHost.EndsWith(".cdninstagram.com",StringComparison.OrdinalIgnoreCase) || uri.IdnHost.EndsWith(".fbcdn.net",StringComparison.OrdinalIgnoreCase));

    public async Task<string> Download(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url,UriKind.Absolute,out var uri) || !AllowedCdn(uri)) throw new InstagramError("Unzulässige Bildquelle.");
        using var client = clients.CreateClient("instagram-cdn");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        using var response = await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > NewsMedia.Limit ||
            response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) throw new InstagramError("Bild konnte nicht geladen werden.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return await media.Store(stream, timeout.Token);
    }

    public static async ValueTask<Stream> ConnectCdn(SocketsHttpConnectionContext context,CancellationToken ct)
    {
        foreach (var address in await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host,AddressFamily.InterNetwork,ct))
        {
            var b=address.GetAddressBytes();
            if (b[0] is 0 or 10 or 127 or >=224 || b[0]==169 && b[1]==254 || b[0]==172 && b[1] is >=16 and <=31 ||
                b[0]==192 && b[1] is 168 or 0 || b[0]==100 && b[1] is >=64 and <=127 || b[0]==198 && b[1] is 18 or 19) continue;
            var socket=new Socket(SocketType.Stream,ProtocolType.Tcp);
            try { await socket.ConnectAsync(address,443,ct); return new NetworkStream(socket,true); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("Keine öffentliche Bildquelle.");
    }
}
