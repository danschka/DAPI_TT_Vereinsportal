using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace TT_Website.Services;

public record EmailConfigurationStatus(
    bool IsConfigured,
    string Message,
    IReadOnlyList<string> Problems);

public class EmailService
{
    private readonly IConfiguration _configuration;
    private readonly SmtpSettingsService _smtpSettings;
    private readonly SiteSettingsService _siteSettingsService;

    public EmailService(
        IConfiguration configuration,
        SiteSettingsService siteSettingsService, SmtpSettingsService smtpSettings)
    {
        _configuration = configuration;
        _smtpSettings = smtpSettings;
        _siteSettingsService = siteSettingsService;
    }

    public async Task SendMemberApplicationEmailAsync(
        string firstName,
        string lastName,
        string email,
        string phone,
        DateTime birthDate,
        string address)
    {
        var settings = await GetValidatedSettingsAsync();

        var body =
$@"Es wurde eine neue Mitgliedsanfrage eingereicht:

Name: {firstName} {lastName}
E-Mail: {email}
Telefon: {phone}
Geburtsdatum: {birthDate:dd.MM.yyyy}
Adresse: {address}

Eingereicht am: {DateTime.Now:dd.MM.yyyy HH:mm}";

        await SendPlainTextEmailAsync(settings, "Neue Mitgliedsanfrage", body);
    }

    public async Task SendMasterDataChangeEmailAsync(
        string salutation,
        string firstName,
        string lastName,
        string email,
        string phone,
        string address,
        string changeDetails,
        string messageText)
    {
        var settings = await GetValidatedSettingsAsync();

        var body =
$@"Es wurde eine Stammdatenänderung eingereicht:

Anrede: {salutation}
Name: {firstName} {lastName}
E-Mail: {email}
Telefon: {phone}
Adresse: {address}
Änderung: {changeDetails}

Mitteilung:
{messageText}

Eingereicht am: {DateTime.Now:dd.MM.yyyy HH:mm}";

        await SendPlainTextEmailAsync(settings, "Stammdatenänderung", body);
    }

    public async Task<EmailConfigurationStatus> GetConfigurationStatusAsync()
    {
        try
        {
            var settings = await _smtpSettings.GetAsync();
            var problems = SmtpSettingsService.Validate(settings);
            if (!IsValidEmail(await GetRecipientEmailAsync())) problems.Add("Ziel-E-Mail");
            return problems.Count == 0
                ? new(true, "E-Mail-Versand ist vollständig konfiguriert. Die Verbindung kann mit einer Test-E-Mail geprüft werden.", [])
                : new(false, "E-Mail-Versand ist noch nicht vollständig konfiguriert.", problems);
        }
        catch (InvalidOperationException ex)
        {
            return new(false, ex.Message, []);
        }
    }

    private async Task<EmailSettings> GetValidatedSettingsAsync()
    {
        var settings = await _smtpSettings.GetAsync();
        var problems = SmtpSettingsService.Validate(settings);
        var recipient = await GetRecipientEmailAsync();
        if (!IsValidEmail(recipient)) problems.Add("Ziel-E-Mail");
        if (problems.Count > 0)
            throw new InvalidOperationException("E-Mail-Versand ist nicht vollständig konfiguriert: " + string.Join(", ", problems));
        return new(settings, recipient);
    }

    public async Task SendTestEmailAsync()
    {
        await SendPlainTextEmailAsync(await GetValidatedSettingsAsync(), "Test-E-Mail – TT Vereinsportal",
            "Der SMTP-Versand des TT Vereinsportals funktioniert. Diese Nachricht wurde über den Adminbereich angefordert.");
    }

    private static async Task SendPlainTextEmailAsync(EmailSettings settings, string subject, string body)
    {
        var smtp = settings.Smtp;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(smtp.FromName, smtp.FromEmail));
        message.To.Add(new MailboxAddress("Verein", settings.ToEmail));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };
        using var client = new SmtpClient { Timeout = 15000 };
        var security = smtp.Security switch
        {
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            "StartTls" => SecureSocketOptions.StartTls,
            _ => smtp.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls
        };
        try
        {
            await client.ConnectAsync(smtp.Server, smtp.Port, security);
            await client.AuthenticateAsync(smtp.Username, smtp.Password);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Provider responses can contain credentials or personal data; never show them in the UI.
            throw new InvalidOperationException("SMTP-Versand fehlgeschlagen. Bitte Server, Port, Verschlüsselung und Zugangsdaten prüfen.", ex);
        }
    }

    private async Task<string> GetRecipientEmailAsync()
    {
        var stored = await _siteSettingsService.GetValueAsync(SiteSettingsService.MemberApplicationRecipientEmail);
        return IsValidEmail(stored) ? stored! : _configuration["EmailSettings:ToEmail"] ?? "";
    }

    private static bool IsValidEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) && System.Net.Mail.MailAddress.TryCreate(value, out var address) && address.Address == value;

    private sealed record EmailSettings(SmtpConfiguration Smtp, string ToEmail);
}