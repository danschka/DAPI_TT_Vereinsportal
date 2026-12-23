using System.Net.Mail;
using System.Text.Json.Serialization;

namespace TT_Website.Models;

public sealed record ChairContact
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string? PhotoPath { get; set; }

    [JsonIgnore]
    public bool HasDetails => !string.IsNullOrWhiteSpace(Name) || !string.IsNullOrWhiteSpace(Email)
        || !string.IsNullOrWhiteSpace(Phone) || !string.IsNullOrWhiteSpace(Address) || !string.IsNullOrWhiteSpace(PhotoPath);

    [JsonIgnore]
    public string? EmailLink
    {
        get
        {
            var email = Email.Trim();
            if (!MailAddress.TryCreate(email, out var address) || address.Address != email
                || email.Any(char.IsWhiteSpace)) return null;
            return $"mailto:{Uri.EscapeDataString(address.User)}@{Uri.EscapeDataString(address.Host)}";
        }
    }

    [JsonIgnore]
    public string? PhoneLink
    {
        get
        {
            var phone = Phone.Trim();
            if (phone.StartsWith('+')) phone = phone[1..].Replace("(0)", "");
            if (!phone.Any(char.IsAsciiDigit) || phone.Any(c => !char.IsAsciiDigit(c) && !" ()-./".Contains(c))) return null;
            return "tel:" + (Phone.TrimStart().StartsWith('+') ? "+" : "") + string.Concat(phone.Where(char.IsAsciiDigit));
        }
    }

    public ChairContact Normalized()
    {
        var result = this with { Name = Name.Trim(), Email = Email.Trim(), Phone = Phone.Trim(), Address = Address.Trim() };
        if (result.Email.Length > 0 && result.EmailLink is null)
            throw new InvalidOperationException("Bitte eine gültige E-Mail-Adresse für den Vorsitzenden eingeben.");
        if (result.Phone.Length > 0 && result.PhoneLink is null)
            throw new InvalidOperationException("Bitte eine gültige Telefonnummer für den Vorsitzenden eingeben.");
        return result;
    }
}
