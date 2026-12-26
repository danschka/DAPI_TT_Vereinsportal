using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using TT_Website.Models;

namespace TT_Website.Services;

// Only these public settings are sent to the editor. The saved secret is write-only.
public sealed class InstagramSetup
{
    public string AppId { get; set; } = "";
    public string ConfigId { get; set; } = "";
    public string Username { get; set; } = "";
    public bool HasSecret { get; init; }
    internal bool Valid => Regex.IsMatch(AppId, @"^[1-9][0-9]{0,39}\z")
        && Regex.IsMatch(ConfigId, @"^[1-9][0-9]{0,39}\z")
        && Regex.IsMatch(Username, @"^[a-zA-Z0-9_.]{1,30}\z");
    public bool Ready => Valid && HasSecret;
}

public sealed partial class InstagramSync
{
    internal const string Saved = "Meta-Einstellungen gespeichert.";
    private readonly IDataProtector appVault = protection.CreateProtector("TT_Website.Instagram.MetaApp.v1");

    internal InstagramSetup Setup(InstagramConnection row)
    {
        var defaults = !string.IsNullOrWhiteSpace(api.DefaultConfigId);
        var id = row.MetaAppId ?? (defaults ? api.DefaultAppId : null) ?? "";
        return new()
        {
            AppId = id,
            ConfigId = row.ConfigId ?? api.DefaultConfigId ?? "",
            Username = row.ExpectedUsername ?? api.Expected.TrimStart('@'),
            HasSecret = !string.IsNullOrEmpty(row.ProtectedAppSecret) ||
                (defaults && id == api.DefaultAppId && !string.IsNullOrWhiteSpace(api.DefaultSecret))
        };
    }

    private string Secret(InstagramConnection row, InstagramSetup setup)
    {
        if (!setup.Ready || !api.ValidEndpoint) throw new InstagramError("Bitte zuerst die Meta-App einrichten.");
        if (row.ProtectedAppSecret is null) return api.DefaultSecret!;
        try { return appVault.CreateProtector(setup.AppId).Unprotect(row.ProtectedAppSecret); }
        catch (CryptographicException) { throw new InstagramError("Bitte das Meta App Secret erneut speichern."); }
    }

    internal Task<string> SaveSetup(InstagramSetup input, string secret) => Mutate(row =>
    {
        var previous = Setup(row);
        var next = new InstagramSetup
        {
            AppId = input.AppId.Trim(), ConfigId = input.ConfigId.Trim(),
            Username = input.Username.Trim().TrimStart('@').ToLowerInvariant()
        };
        if (!next.Valid)
            throw new InstagramError("Bitte numerische App-ID und Konfigurations-ID sowie den Instagram-Benutzernamen prüfen.");
        if (!api.ValidEndpoint) throw new InstagramError("Bitte die HTTPS-Weiterleitung und API-Version auf dem Server prüfen.");
        if (secret.Length == 0 && (next.AppId != previous.AppId || !previous.HasSecret))
            throw new InstagramError("Für diese App bitte das Meta App Secret eingeben.");
        if (secret.Length > 256 || secret.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
            throw new InstagramError("Das App Secret enthält Leerzeichen, Steuerzeichen oder ist zu lang.");
        if (row.Token.Length > 0 && row.BusinessId != null &&
            (previous.AppId != next.AppId || previous.ConfigId != next.ConfigId ||
             !string.Equals(previous.Username,next.Username,StringComparison.OrdinalIgnoreCase)))
            throw new InstagramError("Vor einem Wechsel von App, Konfiguration oder Benutzername bitte die Verbindung trennen.");

        if (secret.Length > 0)
            row.ProtectedAppSecret = appVault.CreateProtector(next.AppId).Protect(secret);
        row.MetaAppId = next.AppId;
        row.ConfigId = next.ConfigId;
        row.ExpectedUsername = next.Username;
        row.InviteHash = row.StateHash = null;
        row.LinkExpiry = null;
        return Task.FromResult(Saved);
    }, default);
}
