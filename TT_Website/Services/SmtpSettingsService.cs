using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace TT_Website.Services;

public sealed class SmtpConfiguration
{
    public string Server { get; set; } = "";
    public int Port { get; set; } = 587;
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "TT Vereinsportal";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Security { get; set; } = "Auto";
}

public sealed class SmtpSettingsService(
    SiteSettingsService settings, IConfiguration configuration, IDataProtectionProvider protection)
{
    public const string SettingsKey = "smtp_configuration_protected";
    private readonly IDataProtector protector = protection.CreateProtector("TT_Website.SmtpSettings.v1");

    public async Task<SmtpConfiguration> GetAsync()
    {
        var stored = await settings.GetValueAsync(SettingsKey);
        if (!string.IsNullOrWhiteSpace(stored))
        {
            try
            {
                return JsonSerializer.Deserialize<SmtpConfiguration>(protector.Unprotect(stored))
                    ?? throw new InvalidOperationException("Gespeicherte SMTP-Einstellungen sind ungültig.");
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                throw new InvalidOperationException("SMTP-Einstellungen können nicht entschlüsselt werden. Bitte die Einstellungen erneut speichern oder die ursprünglichen Data-Protection-Schlüssel wiederherstellen.");
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("Gespeicherte SMTP-Einstellungen sind ungültig. Bitte erneut speichern.");
            }
        }

        return new SmtpConfiguration
        {
            Server = configuration["EmailSettings:SmtpServer"] ?? "",
            Port = int.TryParse(configuration["EmailSettings:SmtpPort"], out var port) ? port : 587,
            FromEmail = configuration["EmailSettings:FromEmail"] ?? "",
            FromName = configuration["EmailSettings:FromName"] ?? "TT Vereinsportal",
            Username = configuration["EmailSettings:Username"] ?? "",
            Password = configuration["EmailSettings:Password"] ?? "",
            Security = configuration["EmailSettings:Security"] ?? "Auto"
        };
    }

    public async Task SaveAsync(SmtpConfiguration value)
    {
        if (string.IsNullOrEmpty(value.Password))
            value.Password = (await GetAsync()).Password;
        value.Server = value.Server.Trim();
        value.FromEmail = value.FromEmail.Trim();
        value.FromName = value.FromName.Trim();
        value.Username = value.Username.Trim();
        var problems = Validate(value);
        if (problems.Count > 0)
            throw new InvalidOperationException("Bitte prüfen: " + string.Join(", ", problems));
        await settings.SetValueAsync(SettingsKey, protector.Protect(JsonSerializer.Serialize(value)));
    }

    public static List<string> Validate(SmtpConfiguration value)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(value.Server) || value.Server.Any(char.IsWhiteSpace) || value.Server.Contains('/') || value.Server.Contains(':'))
            problems.Add("SMTP-Server (nur Hostname)");
        if (value.Port is < 1 or > 65535) problems.Add("SMTP-Port (1–65535)");
        if (!System.Net.Mail.MailAddress.TryCreate(value.FromEmail, out var address) || address.Address != value.FromEmail)
            problems.Add("Absender-E-Mail");
        if (string.IsNullOrWhiteSpace(value.Username)) problems.Add("SMTP-Benutzername");
        if (string.IsNullOrWhiteSpace(value.Password)) problems.Add("SMTP-Passwort");
        if (value.Security is not ("Auto" or "StartTls" or "SslOnConnect")) problems.Add("Verschlüsselung");
        return problems;
    }
}
