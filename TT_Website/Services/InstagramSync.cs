using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class InstagramGate
{
    internal SemaphoreSlim Lock { get; } = new(1);
    public bool Busy => Lock.CurrentCount == 0;
}

public sealed partial class InstagramSync(DbContextOptions<AppDbContext> options, InstagramApi api,
    IDataProtectionProvider protection, InstagramGate gate, NoticeEvents events, TimeProvider clock)
{
    private readonly IDataProtector vault = protection.CreateProtector("TT_Website.Instagram.v1");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static string RandomCode() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    private static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private async Task<InstagramConnection> Load(AppDbContext db, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("INSERT OR IGNORE INTO InstagramConnections (Id,Account,Username,Token,Automatic,Minutes,Images,Albums,Reels,Hashtags,Link,RetentionDays,Failures,Revision) VALUES (1,'','','',1,120,1,1,1,1,1,90,0,0)",ct);
        return await db.InstagramConnections.SingleAsync(ct);
    }

    public async Task<InstagramConnection> Read()
    {
        await using var db = new AppDbContext(options);
        return await db.InstagramConnections.AsNoTracking().SingleOrDefaultAsync() ?? new();
    }

    private async Task<string> Mutate(Func<InstagramConnection,Task<string>> change,CancellationToken ct)
    {
        if (!await gate.Lock.WaitAsync(0,ct)) return "Es läuft bereits eine Prüfung. Bitte später erneut versuchen.";
        try
        {
            await using var db = new AppDbContext(options);
            var row = await Load(db,ct);
            if (row.LeaseUntil > Now) return "Es läuft bereits eine Prüfung.";
            var message = await change(row);
            row.Revision++;
            await db.SaveChangesAsync(ct);
            return message;
        }
        catch (DbUpdateConcurrencyException) { return "Einstellungen wurden inzwischen geändert. Bitte neu laden."; }
        catch (InstagramError ex) { return ex.Message; }
        catch (Exception) when (!ct.IsCancellationRequested) { return InstagramApi.Failed; }
        finally { gate.Lock.Release(); }
    }

    internal Task<string> Settings(InstagramConnection input) => Mutate(c =>
    {
        if (input.Minutes is < 15 or > 10080 || input.RetentionDays is < 0 or > 3650)
            throw new InstagramError("Intervall 15–10080 Minuten, Aufbewahrung 0–3650 Tage.");
        if (c.Minutes != input.Minutes || c.Automatic != input.Automatic || c.Token.Length == 0)
            c.Next = !input.Automatic || c.Token.Length == 0 ? null : Now.AddMinutes(input.Minutes);
        c.Minutes=input.Minutes; c.Automatic=input.Automatic; c.Images=input.Images; c.Albums=input.Albums;
        c.Reels=input.Reels; c.Hashtags=input.Hashtags; c.Link=input.Link; c.RetentionDays=input.RetentionDays;
        return Task.FromResult("Einstellungen gespeichert.");
    },default);

    internal Task<string> Disconnect() => Mutate(c =>
    {
        c.Token=""; c.Avatar=null; c.Expires=c.Refresh=c.Next=c.Connected=c.LinkExpiry=null;
        c.StateHash=c.InviteHash=c.Error=null;
        c.BusinessId=c.SystemUserId=null;
        return Task.FromResult("Verbindung getrennt. Bei Bedarf auch in Instagram die App-Berechtigung entfernen.");
    },default);

    internal Task<string> Invite() => Mutate(c =>
    {
        _ = Secret(c,Setup(c));
        var key=RandomCode();
        c.LinkExpiry=Now.AddMinutes(15);
        c.InviteHash=Digest(key);
        c.StateHash=null;
        return Task.FromResult(new Uri(api.Redirect).GetLeftPart(UriPartial.Authority)+"/instagram/connect#"+key);
    },default);

    internal Task<string> Begin(string key,string cookie) => Mutate(c =>
    {
        var setup = Setup(c);
        if (!setup.Ready || !api.ValidEndpoint || c.InviteHash!=Digest(key) || !(c.LinkExpiry>Now)) throw new InstagramError("Link ungültig oder abgelaufen.");
        var state=RandomCode();
        c.InviteHash=null; c.StateHash=Digest(state+":"+cookie);
        return Task.FromResult(api.Authorize(state,setup.AppId,setup.ConfigId));
    },default);

    private void Store(InstagramConnection c,IgToken token)
    {
        c.Token=vault.Protect(token.Value);
        c.Expires=token.Seconds is int lifetime ? Now.AddSeconds(lifetime) : null;
        c.Refresh=token.Seconds is int duration ? Now.AddSeconds(duration - Math.Min(10*86400,duration/5)) : null;
        c.Error=null;
    }

    internal async Task<string> Callback(string state,string cookie,string code,CancellationToken ct,bool canceled=false)
    {
        if (state.Length!=64 || cookie.Length!=64 || code.Length > 4096) return "Ungültige Autorisierung.";
        var hash=Digest(state+":"+cookie);
        return await Mutate(async c =>
        {
            if (c.StateHash!=hash || !(c.LinkExpiry>Now)) throw new InstagramError("Autorisierung ungültig oder abgelaufen.");
            // Consume before exchanging the code, even when Meta is unavailable.
            await using var claim = new AppDbContext(options);
            if (await claim.InstagramConnections.Where(x => x.StateHash==hash && x.Revision==c.Revision)
                .ExecuteUpdateAsync(set=>set.SetProperty(x=>x.StateHash,(string?)null),ct)!=1) throw new InstagramError("Link schon verwendet.");
            c.StateHash=null;
            c.LinkExpiry=null;
            if (canceled || code.Length == 0)
                return "Anmeldung abgebrochen. Für einen neuen Versuch bitte einen neuen Link erstellen.";
            var setup=Setup(c);
            var token=await api.Exchange(code,setup.AppId,Secret(c,setup),ct);
            var profile=await api.Profile(token.Value,setup.Username,ct);
            if (c.Account.Length>0 && profile.Id!=c.Account) throw new InstagramError("Abweichende Instagram-Konto-ID.");
            if (c.BusinessId!=null && profile.BusinessId!=c.BusinessId) throw new InstagramError("Abweichendes Business-Portfolio.");
            c.MetaAppId=setup.AppId; c.ConfigId=setup.ConfigId; c.ExpectedUsername=setup.Username;
            c.BusinessId=profile.BusinessId; c.SystemUserId=profile.SystemUserId;
            c.Account=profile.Id; c.Username=profile.Username;
            c.Activated ??= Now;
            c.Connected=Now;
            c.Next=c.Automatic ? Now.AddMinutes(c.Minutes) : null;
            c.Failures=0;
            Store(c,token);
            c.Avatar=null;
            if (profile.Picture != null)
                try { c.Avatar=await api.Download(profile.Picture,ct); } catch when (!ct.IsCancellationRequested) { }
            return "Instagram wurde verbunden. Dieses Fenster kann geschlossen werden.";
        },ct);
    }

    internal Task<string> Check(CancellationToken ct) => Mutate(async c =>
    {
        try
        {
            if (c.Token=="" || c.BusinessId==null || c.Expires<=Now) throw new InstagramError(InstagramApi.Renew);
            var account=await api.Profile(vault.Unprotect(c.Token),Setup(c).Username,ct);
            RequireSameAccount(c,account);
            c.Username=account.Username;
            c.Error=null;
            return "Verbindung bestätigt.";
        }
        catch (InstagramError ex) when (ex.Message is InstagramApi.Renew or InstagramApi.MissingAccount)
        {
            c.Error=InstagramApi.Renew;
            c.Refresh=c.Next=null;
            return ex.Message;
        }
    },ct);

    private static void RequireSameAccount(InstagramConnection c, IgProfile profile)
    {
        if (profile.BusinessId!=c.BusinessId || profile.Id!=c.Account || profile.SystemUserId!=c.SystemUserId)
            throw new InstagramError(InstagramApi.Renew);
    }

    internal async Task<string> Run(bool automatic=false, bool retry=false, CancellationToken ct=default)
    {
        if (!await gate.Lock.WaitAsync(0,ct)) return "Eine Prüfung läuft bereits.";
        try
        {
            await using var db = new AppDbContext(options);
            var c=await db.InstagramConnections.SingleOrDefaultAsync(ct);
            if (c==null || c.Token=="" || !c.Activated.HasValue) return "Bitte zuerst Instagram verbinden.";
            // A legacy Instagram Login token must never be sent to the Unified Login API.
            if (c.BusinessId==null || c.SystemUserId==null || c.Error==InstagramApi.Renew) return InstagramApi.Renew;
            var due=c.Automatic && !(c.Next>Now);
            if (automatic && !due && !(c.Refresh<=Now)) return "";
            if (c.LeaseUntil > Now) return "Eine Prüfung läuft bereits.";
            if (c.Expires<=Now) { c.Error=InstagramApi.Renew; c.Refresh=c.Next=null; await db.SaveChangesAsync(ct); return c.Error; }
            c.LeaseUntil=Now.AddMinutes(12);
            c.Revision++;
            if (!automatic || due) c.LastAttempt=Now;
            await db.SaveChangesAsync(ct);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                var token=vault.Unprotect(c.Token);
                if (c.Refresh<=Now)
                {
                    var setup=Setup(c);
                    try
                    {
                        var refreshed=await api.Refresh(token,Secret(c,setup),c.BusinessId,c.SystemUserId,timeout.Token);
                        var profile=await api.Profile(refreshed.Value,setup.Username,timeout.Token);
                        RequireSameAccount(c,profile);
                        Store(c,refreshed);
                        token=refreshed.Value;
                    }
                    catch (InstagramError ex) when (ex.Message == InstagramApi.Denied)
                    {
                        // Missing business_management must not interrupt imports with a still valid token.
                        c.Refresh=null;
                    }
                    await db.SaveChangesAsync(timeout.Token);
                }
                if (automatic && !due) return "";
                var checkedThrough=Now;
                var (created,errors)=await Import(c,token,retry,automatic,timeout.Token);
                if (errors>0) throw new InstagramError($"{created} Entwürfe erstellt. {errors} Importe fehlgeschlagen. Bitte erneut versuchen.");
                if (!retry) c.LastSuccess=checkedThrough;
                c.Error=null; c.Failures=0;
                if (automatic) c.Next=Now.AddMinutes(c.Minutes);
                return created switch { 0=>"Keine neuen Instagram-Beiträge gefunden.",1=>"1 neuer News-Entwurf wurde erstellt.",_=>$"{created} neue News-Entwürfe wurden erstellt." };
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                c.Error=ex switch
                {
                    CryptographicException or InstagramError { Message: InstagramApi.MissingAccount } => InstagramApi.Renew,
                    InstagramError e=>e.Message,
                    _=>InstagramApi.Failed
                };
                c.Failures++;
                var delay=Math.Min(120,5*(1<<Math.Min(5,c.Failures-1)));
                if (c.Error==InstagramApi.Renew) c.Refresh=c.Next=null;
                else
                {
                    if (c.Refresh<=Now) c.Refresh=Now.AddMinutes(delay);
                    if (automatic && due) c.Next=Now.AddMinutes(delay);
                }
                return c.Error;
            }
            finally
            {
                c.LeaseUntil=null;
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (DbUpdateConcurrencyException) { return "Prüfung bereits gestartet."; }
        catch when (!ct.IsCancellationRequested) { return InstagramApi.Failed; }
        finally { gate.Lock.Release(); }
    }

    private async Task<(int,int)> Import(InstagramConnection c,string token,bool retry,bool automatic,CancellationToken ct)
    {
        await using var db=new AppDbContext(options);
        int created=0,errors=0;
        var known=await db.InstagramImports.Where(d=>d.Account==c.Account).Select(d=>d.MediaId).ToHashSetAsync(ct);
        var failed=await db.InstagramImports.Where(d=>d.Account==c.Account && d.Status==ReviewState.ImportFailed && (retry || d.Attempts<4)).ToListAsync(ct);
        async Task Process(InstagramImport row, IgPost? post)
        {
            try
            {
                post ??= await api.Retry(row.MediaId,token,ct);
                if (post.Id!=row.MediaId || post.Product=="STORY") throw new InstagramError(InstagramApi.Failed);
                row.Draft=await api.CreateDraft(post,c,token,ct);
                row.Status=ReviewState.Pending;
                row.Created=Now;
            }
            catch (InstagramError ex) when (ex.Message is InstagramApi.Limited or InstagramApi.Renew)
            {
                // Leave the checkpoint unchanged and stop making requests for this account.
                throw;
            }
            catch when (!ct.IsCancellationRequested)
            {
                row.Status=ReviewState.ImportFailed;
                errors++;
            }
            row.Attempts++; row.Revision++; row.Changed=Now;
            if (row.Id==0) db.InstagramImports.Add(row);
            await db.SaveChangesAsync(ct);
            if (row.Status==ReviewState.Pending) { created++; events.Notify(); }
        }
        if (retry || automatic)
            foreach (var row in failed) await Process(row,null);
        if (retry) return (created,errors);
        var since = DateTime.SpecifyKind(c.Activated!.Value,DateTimeKind.Utc);
        if (c.LastSuccess?.AddHours(-24) > since) since = c.LastSuccess.Value.AddHours(-24);
        await foreach (var post in api.Posts(c.Account,token,since,ct))
        {
            if (post.Posted<=c.Activated || !known.Add(post.Id)) continue;
            if (!(post.Type switch { "IMAGE"=>c.Images, "VIDEO"=>c.Reels, "CAROUSEL_ALBUM"=>c.Albums, _=>false })) continue;
            await Process(new() { Account=c.Account,MediaId=post.Id,Permalink=post.Permalink,Posted=post.Posted },post);
        }
        return (created,errors);
    }
}
