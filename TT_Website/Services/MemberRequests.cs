using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public sealed class MemberDeclarations
{
    public string CancelTitle { get; set; } = "Kündigung der Mitgliedschaft";
    public string Cancel { get; set; } = "Hiermit kündige ich meine Mitgliedschaft beim TSV 1883 Bogen Tischtennis e.V. zum nächstmöglichen Zeitpunkt. Ich bitte um eine schriftliche Bestätigung der Kündigung unter Angabe des Beendigungszeitpunkts.";
    public string ChangeTitle { get; set; } = "Änderung meiner Stammdaten";
    public string Change { get; set; } = "Hiermit teile ich dem TSV 1883 Bogen Tischtennis e.V. eine Änderung meiner persönlichen Daten mit und bitte um entsprechende Aktualisierung der bei Ihnen hinterlegten Mitgliedsdaten.";
    public string SupportTitle { get; set; } = "Wechsel zur Fördermitgliedschaft";
    public string Support { get; set; } = "Hiermit beantrage ich die Umstellung meiner bisherigen Mitgliedschaft beim TSV 1883 Bogen Tischtennis e.V. auf eine Fördermitgliedschaft zum nächstmöglichen Zeitpunkt.";
}

public sealed class MemberAddress
{
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
    public string Street { get; set; } = "";
    public string Number { get; set; } = "";
    public string Zip { get; set; } = "";
    public string City { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";

    public Dictionary<string,string> Fields() => new()
    {
        ["Vorname"]=First, ["Nachname"]=Last, ["Straße"]=Street, ["Hausnummer"]=Number,
        ["Postleitzahl"]=Zip, ["Ort"]=City, ["E-Mail-Adresse"]=Email, ["Telefonnummer"]=Phone
    };
    public static bool Invalid(string s) => s.Length > 160 || s.Any(ch=>char.IsControl(ch) || ch is '\u2028' or '\u2029');
    public string? Validate(bool required)
    {
        var fields=Fields();
        if (fields.Values.Any(Invalid)) return "Bitte einzeilige Angaben mit höchstens 160 Zeichen verwenden.";
        if (required && fields.Any(x=>x.Key!="Telefonnummer" && string.IsNullOrWhiteSpace(x.Value)))
            return "Bitte alle bisherigen Mitgliedsdaten und die Anschrift vollständig angeben.";
        if (Email.Length>0 && !EmailSettingsService.IsValidEmail(Email.Trim())) return "Bitte eine gültige E-Mail-Adresse eingeben.";
        if (Zip.Length>0 && !Regex.IsMatch(Zip.Trim(),@"^[\p{L}\d][\p{L}\d -]{1,11}$")) return "Bitte die Postleitzahl prüfen.";
        if (Phone.Length>0 && !Regex.IsMatch(Phone.Trim(),@"^[0-9+() ./-]{3,40}$")) return "Bitte die Telefonnummer prüfen.";
        return null;
    }
    public string Lines() => string.Join("\n", Fields().Where(f=>!string.IsNullOrWhiteSpace(f.Value)).Select(f=>$"{f.Key}: {f.Value.Trim()}"));
}

public sealed class MemberRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public MemberAddress Current { get; set; } = new();
    public MemberAddress Updated { get; set; } = new();
    public string Salutation { get; set; } = "";
    public bool Cancel { get; set; }
    public bool Change { get; set; }
    public bool Support { get; set; }
    public bool Specific { get; set; }
    public DateOnly? CancelOn { get; set; }
    public DateOnly? SupportOn { get; set; }
    public string Notes { get; set; } = "";
    public string Website { get; set; } = "";
    public string Action => Cancel ? "Jetzt kündigen" : Support ? "Fördermitgliedschaft beantragen" : "Änderung absenden";
    public string? Validate()
    {
        if (Id==Guid.Empty || Website.Length>0 || MemberAddress.Invalid(Salutation)) return "Bitte Eingaben prüfen.";
        if (Current.Validate(true) is {} invalid) return invalid;
        if (!Cancel && !Change && !Support) return "Bitte mindestens ein Anliegen auswählen.";
        if (Cancel && Support) return "Kündigung und Fördermitgliedschaft können nicht gleichzeitig beantragt werden.";
        if (Cancel && Specific && !CancelOn.HasValue) return "Bitte das gewünschte Kündigungsdatum eintragen.";
        if (Change && Updated.Validate(false) is {} error) return error;
        if (Change && !Updated.Fields().Any(f=>!string.IsNullOrWhiteSpace(f.Value) && f.Value.Trim()!=Current.Fields()[f.Key].Trim()))
            return "Bitte mindestens eine geänderte Angabe eintragen.";
        if (Notes.Length>2000 || Notes.Contains('\0')) return "Anmerkungen dürfen maximal 2000 Zeichen enthalten.";
        return null;
    }

    public RequestLetter Compose(MemberDeclarations texts)
    {
        if (Validate() is {} problem) throw new InvalidOperationException(problem);
        var kinds=new List<string>();
        var body=new StringBuilder("Bisherige Mitgliedsdaten und Anschrift\n");
        if (Salutation.Length>0) body.AppendLine("Anrede: "+Salutation);
        body.AppendLine(Current.Lines());
        void Add(string kind,string heading,string declaration,DateOnly? date=null)
        {
            kinds.Add(kind);
            body.AppendLine().AppendLine(heading).AppendLine(declaration);
            if (date.HasValue) body.AppendLine($"Abweichend davon gewünschter Termin: {date:dd.MM.yyyy}");
        }
        if (Cancel) Add("Kündigung",texts.CancelTitle,texts.Cancel,Specific ? CancelOn : null);
        if (Change)
        {
            Add("Stammdatenänderung",texts.ChangeTitle,texts.Change);
            body.AppendLine().AppendLine("Neue Mitgliedsdaten").AppendLine(Updated.Lines());
        }
        if (Support) Add("Fördermitgliedschaft",texts.SupportTitle,texts.Support,SupportOn);
        if (!string.IsNullOrWhiteSpace(Notes)) body.AppendLine().AppendLine("Weitere Informationen oder Anmerkungen").Append(Notes);
        return new(Id,Current.Email.Trim(),$"TSV 1883 Bogen – {string.Join(" und ",kinds)} – {Current.First.Trim()} {Current.Last.Trim()}",body.ToString());
    }
}

public record RequestLetter(Guid Id,string Email,string Subject,string Text)
{
    public string Body(DateTime at, bool confirmation) =>
        $"Vorgangsnummer: {Id}\nEingang am {PortalTime.Display(at)} Uhr (Europe/Berlin)\n\n" +
        (confirmation ? "Wir bestätigen den Eingang deiner Erklärung. Die Prüfung steht noch aus. Ein Vertragsende oder die Umsetzung der Änderung ist damit noch nicht bestätigt.\n\n" : "") + Text;
}

public sealed class MemberRequests(DbContextOptions<AppDbContext> options, IDataProtectionProvider protection,
    MemberDeclarations declarations, TimeProvider clock)
{
    private readonly IDataProtector vault=protection.CreateProtector("TT_Website.MemberRequests.v1");
    private readonly ITimeLimitedDataProtector tickets=protection.CreateProtector("TT_Website.RequestReview.v1").ToTimeLimitedDataProtector();

    public string Review(MemberRequest request)
    {
        var letter=request.Compose(declarations);
        return tickets.Protect(JsonSerializer.Serialize(letter),TimeSpan.FromMinutes(30));
    }

    public async Task<MemberMessage> Receive(string ticket,CancellationToken ct)
    {
        var json=tickets.Unprotect(ticket);
        var letter=JsonSerializer.Deserialize<RequestLetter>(json)!;
        var now=clock.GetUtcNow().UtcDateTime;
        var fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(letter.Text)));
        await using var db=new AppDbContext(options);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var cutoff=now.AddMinutes(-10);
        var exists=await db.MemberMessages.FirstOrDefaultAsync(m=>m.Id==letter.Id || m.Fingerprint==fingerprint && m.Received>cutoff,ct);
        if (exists!=null) return exists;
        var row=new MemberMessage {Id=letter.Id,Received=now,Next=now,Payload=vault.Protect(json),Fingerprint=fingerprint};
        db.MemberMessages.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }
    internal RequestLetter Open(MemberMessage row) => JsonSerializer.Deserialize<RequestLetter>(vault.Unprotect(row.Payload))!;

    public static async Task<IResult> Submit(HttpContext http,AppDbContext db,MemberRequests service)
    {
        http.Response.Headers.CacheControl="no-store";
        if (!await db.ContentPages.AnyAsync(x=>x.Slug=="stammdatenaenderung" && x.IsActive && (x.Parent==null || x.Parent.IsActive)))
            return Results.NotFound();
        var input=await http.Request.ReadFormAsync();
        try
        {
            var row=await service.Receive(input["ticket"].ToString(),http.RequestAborted);
            return Results.Json(new { id=row.Id,time=PortalTime.Display(row.Received) });
        }
        catch (CryptographicException) { return Results.BadRequest(); }
        catch { return Results.StatusCode(503); }
    }
}

public interface IRequestDelivery
{
    Task SendRequestAsync(RequestLetter letter,DateTime received,bool confirmation,CancellationToken ct);
}

public sealed class MemberOutbox(AppDbContext db,MemberRequests service,IRequestDelivery email,TimeProvider clock)
{
    public async Task Drain(CancellationToken ct)
    {
        var now=clock.GetUtcNow().UtcDateTime;
        var ids=await db.MemberMessages.AsNoTracking().Where(x=>x.Completed==null && x.Next<=now)
            .OrderBy(x=>x.Next).Select(x=>x.Id).Take(12).ToListAsync(ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            var lease=clock.GetUtcNow().UtcDateTime.AddMinutes(5);
            if (await db.MemberMessages.Where(x=>x.Id==id && x.Completed==null && x.Next<=now)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Next,lease).SetProperty(x=>x.Problem,(string?)null),ct)==0) continue;
            var row=await db.MemberMessages.SingleAsync(x=>x.Id==id,ct);
            await db.Entry(row).ReloadAsync(ct);
            row.Attempts++;
            foreach (var confirm in new[]{false,true})
            {
                if (confirm ? row.ToMember : row.ToClub) continue;
                try
                {
                    await email.SendRequestAsync(service.Open(row),row.Received,confirm,ct);
                    if (confirm) row.ToMember=true; else row.ToClub=true;
                }
                catch when (!ct.IsCancellationRequested)
                {
                    row.Problem="Versand fehlgeschlagen. Zugang, Versandart und Zieladresse prüfen.";
                }
                await db.SaveChangesAsync(ct);
            }
            if (row.ToClub && row.ToMember)
            {
                row.Completed=clock.GetUtcNow().UtcDateTime;
                row.Problem=null;
                row.Payload="";
            }
            else row.Next=clock.GetUtcNow().UtcDateTime.AddMinutes(Math.Min(720,1<<Math.Min(10,row.Attempts)));
            await db.SaveChangesAsync(ct);
        }
        await db.MemberMessages.Where(x=>x.Completed<now.AddDays(-30)).ExecuteDeleteAsync(ct);
    }
}

public sealed class OutboxWorker(IServiceScopeFactory scopes,ILogger<OutboxWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MemberOutbox>().Drain(stoppingToken);
            }
            catch when (!stoppingToken.IsCancellationRequested) { log.LogWarning("Versandwarteschlange momentan nicht verfügbar."); }
            await Task.Delay(TimeSpan.FromSeconds(15),stoppingToken);
        }
    }
}
