using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace TT_Website.Services;

public enum EmailProvider { Smtp, MicrosoftGraph }

public sealed class GraphConfiguration
{
    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string Sender { get; set; } = "";
}

public sealed class EmailDeliverySettings
{
    // Older encrypted records contain only the SMTP fields.
    public EmailProvider Provider { get; set; } = EmailProvider.Smtp;
    public GraphConfiguration Graph { get; set; } = new();
    public string Server { get; set; } = "";
    public int Port { get; set; } = 587;
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "TT Vereinsportal";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Security { get; set; } = "Auto";
}

public sealed class EmailSettingsService(
    SiteSettingsService settings, IConfiguration configuration, IDataProtectionProvider protection)
{
    public const string SettingsKey = "smtp_configuration_protected";
    private readonly IDataProtector protector = protection.CreateProtector("TT_Website.SmtpSettings.v1");

    public async Task<EmailDeliverySettings> GetAsync()
    {
        var stored = await settings.GetValueAsync(SettingsKey);
        if (!string.IsNullOrWhiteSpace(stored))
        {
            try
            {
                return JsonSerializer.Deserialize<EmailDeliverySettings>(protector.Unprotect(stored))
                    ?? throw new InvalidOperationException("Gespeicherte E-Mail-Einstellungen sind ungültig.");
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                throw new InvalidOperationException("E-Mail-Einstellungen können nicht entschlüsselt werden. Bitte die ursprünglichen Data-Protection-Schlüssel wiederherstellen.");
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("Gespeicherte E-Mail-Einstellungen sind ungültig.");
            }
        }

        return new EmailDeliverySettings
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

    public async Task SaveAsync(EmailDeliverySettings value)
    {
        var saved = await GetAsync();
        saved.Provider = value.Provider;
        // Only update the selected provider. Never put stored secrets back into the form model.
        if (value.Provider == EmailProvider.MicrosoftGraph)
        {
            var input = value.Graph;
            var sameApp = string.Equals(saved.Graph.TenantId, input.TenantId.Trim(), StringComparison.OrdinalIgnoreCase)
                       && string.Equals(saved.Graph.ClientId, input.ClientId.Trim(), StringComparison.OrdinalIgnoreCase);
            saved.Graph = new GraphConfiguration
            {
                TenantId = input.TenantId.Trim(),
                ClientId = input.ClientId.Trim(),
                Sender = input.Sender.Trim(),
                ClientSecret = sameApp && string.IsNullOrEmpty(input.ClientSecret) ? saved.Graph.ClientSecret : input.ClientSecret
            };
        }
        else if (value.Provider == EmailProvider.Smtp)
        {
            saved.Server = value.Server.Trim();
            saved.Port = value.Port;
            saved.Security = value.Security;
            saved.FromEmail = value.FromEmail.Trim();
            saved.FromName = value.FromName.Trim();
            saved.Username = value.Username.Trim();
            if (!string.IsNullOrEmpty(value.Password)) saved.Password = value.Password;
        }
        var problems = Validate(saved);
        if (problems.Count > 0)
            throw new InvalidOperationException("Bitte prüfen: " + string.Join(", ", problems));
        await settings.SetValueAsync(SettingsKey, protector.Protect(JsonSerializer.Serialize(saved)));
    }

    public static List<string> Validate(EmailDeliverySettings value)
    {
        var problems = new List<string>();
        if (value.Provider == EmailProvider.MicrosoftGraph)
        {
            var graph = value.Graph;
            if (!Guid.TryParseExact(graph.TenantId, "D", out var tenant) || tenant == Guid.Empty)
                problems.Add("Mandanten-ID (Tenant-ID)");
            if (!Guid.TryParseExact(graph.ClientId, "D", out var client) || client == Guid.Empty)
                problems.Add("Anwendungs-ID (Client-ID)");
            if (string.IsNullOrWhiteSpace(graph.ClientSecret) || graph.ClientSecret.Any(char.IsWhiteSpace))
                problems.Add("Client-Secret (Wert der aktuellen App)");
            if (!IsValidEmail(graph.Sender) || graph.Sender.IndexOfAny(['/', '\\', '?', '#']) >= 0)
                problems.Add("Absenderpostfach (Benutzerprinzipalname)");
            return problems;
        }
        if (value.Provider != EmailProvider.Smtp) return ["Versandart"];
        if (string.IsNullOrWhiteSpace(value.Server) || value.Server.Any(char.IsWhiteSpace) || value.Server.Contains('/') || value.Server.Contains(':'))
            problems.Add("SMTP-Server (nur Hostname)");
        if (value.Port is < 1 or > 65535) problems.Add("SMTP-Port (1–65535)");
        if (!IsValidEmail(value.FromEmail))
            problems.Add("Absender-E-Mail");
        if (string.IsNullOrWhiteSpace(value.Username)) problems.Add("SMTP-Benutzername");
        if (string.IsNullOrWhiteSpace(value.Password)) problems.Add("SMTP-Passwort");
        if (value.Security is not ("Auto" or "StartTls" or "SslOnConnect")) problems.Add("Verschlüsselung");
        return problems;
    }

    public static bool IsValidEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl) &&
        System.Net.Mail.MailAddress.TryCreate(value, out var address) && address.Address == value;
}
