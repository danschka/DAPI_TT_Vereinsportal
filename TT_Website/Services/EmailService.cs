using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace TT_Website.Services;

public record EmailConfigurationStatus(
    bool IsConfigured,
    string Message,
    IReadOnlyList<string> Problems);

public class EmailService : IRequestDelivery
{
    private readonly IConfiguration _configuration;
    private readonly EmailSettingsService _emailSettings;
    private readonly SiteSettingsService _siteSettingsService;
    private readonly GraphMailSender _graph;

    public EmailService(
        IConfiguration configuration,
        SiteSettingsService siteSettingsService, EmailSettingsService emailSettings, GraphMailSender graph)
    {
        _configuration = configuration;
        _emailSettings = emailSettings;
        _graph = graph;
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
            var settings = await _emailSettings.GetAsync();
            var problems = EmailSettingsService.Validate(settings);
            if (!EmailSettingsService.IsValidEmail(await GetRecipientEmailAsync())) problems.Add("Ziel-E-Mail");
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
        var settings = await _emailSettings.GetAsync();
        var problems = EmailSettingsService.Validate(settings);
        var recipient = await GetRecipientEmailAsync();
        if (!EmailSettingsService.IsValidEmail(recipient)) problems.Add("Ziel-E-Mail");
        if (problems.Count > 0)
            throw new InvalidOperationException("E-Mail-Versand ist nicht vollständig konfiguriert: " + string.Join(", ", problems));
        return new(settings, recipient);
    }

    public async Task SendRequestAsync(RequestLetter letter, DateTime received, bool confirmation, CancellationToken ct)
    {
        if (!EmailSettingsService.IsValidEmail(letter.Email) || letter.Subject.Any(char.IsControl))
            throw new InvalidOperationException("Ungültige Kopfdaten.");
        var settings = await GetValidatedSettingsAsync();
        if (confirmation) settings = settings with { ToEmail = letter.Email };
        var subject = confirmation ? $"TSV 1883 Bogen – Eingangsbestätigung – {letter.Id}" : letter.Subject;
        await SendPlainTextEmailAsync(settings, subject, letter.Body(received, confirmation), ct);
    }

    public async Task SendTestEmailAsync()
    {
        await SendPlainTextEmailAsync(await GetValidatedSettingsAsync(), "Test-E-Mail – TT Vereinsportal",
            "Diese Testnachricht wurde über den Adminbereich des TT Vereinsportals angefordert.");
    }

    private async Task SendPlainTextEmailAsync(EmailSettings settings, string subject, string body, CancellationToken ct = default)
    {
        if (settings.Delivery.Provider == EmailProvider.MicrosoftGraph)
        {
            await _graph.SendAsync(settings.Delivery.Graph, settings.ToEmail, subject, body, ct);
            return;
        }

        var smtp = settings.Delivery;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(smtp.FromName, smtp.FromEmail));
        message.To.Add(new MailboxAddress("", settings.ToEmail));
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
            await client.ConnectAsync(smtp.Server, smtp.Port, security, ct);
            await client.AuthenticateAsync(smtp.Username, smtp.Password, ct);
            await client.SendAsync(message, ct);
            // SMTP already accepted the message. An interrupted QUIT must not trigger resending.
            try { await client.DisconnectAsync(true, ct); }
            catch (Exception ex) when (ex is IOException or MailKit.ProtocolException or OperationCanceledException or MailKit.CommandException) { }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Provider responses can contain credentials or personal data; never show them in the UI.
            throw new InvalidOperationException("SMTP-Versand fehlgeschlagen. Bitte Server, Port, Verschlüsselung und Zugangsdaten prüfen.", ex);
        }
    }

    public async Task<string> GetRecipientEmailAsync()
    {
        var stored = await _siteSettingsService.GetValueAsync(SiteSettingsService.MemberApplicationRecipientEmail);
        return EmailSettingsService.IsValidEmail(stored) ? stored! : _configuration["EmailSettings:ToEmail"] ?? "";
    }

    private sealed record EmailSettings(EmailDeliverySettings Delivery, string ToEmail);
}
