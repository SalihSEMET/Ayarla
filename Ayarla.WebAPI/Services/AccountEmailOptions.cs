using MimeKit;

namespace Ayarla.WebAPI.Services;

public sealed class AccountEmailOptions
{
    public const string SectionName = "AccountEmail";
    public const string DevelopmentProvider = "DevelopmentSink";
    public const string GmailProvider = "Gmail";

    public string Provider { get; set; } = DevelopmentProvider;
    // A configured credential is not permission to send mail. Enable delivery separately.
    public bool DeliveryEnabled { get; set; }
    public string ClientBaseUrl { get; set; } = string.Empty;
    public int AttemptsPerMinute { get; set; } = 5;
    public int AttemptsPer24Hours { get; set; } = 400;
    public GmailAccountEmailOptions Gmail { get; set; } = new();

    public void Validate(bool isDevelopment, bool isIsolatedDemo = false)
    {
        if (Provider != DevelopmentProvider && Provider != GmailProvider)
            throw new InvalidOperationException("AccountEmail:Provider must be DevelopmentSink or Gmail.");
        if (Provider == DevelopmentProvider && !isDevelopment && !isIsolatedDemo)
            throw new InvalidOperationException("The local email sink is forbidden outside Development. Configure Gmail explicitly.");
        if (AttemptsPerMinute is < 1 or > 30 || AttemptsPer24Hours is < 1 or > 450)
            throw new InvalidOperationException("Account email attempt limits must be 1-30 per minute and 1-450 per 24 hours.");
        if (!Uri.TryCreate(ClientBaseUrl, UriKind.Absolute, out var url) ||
            (url.Scheme != "https" && !(isDevelopment && url.IsLoopback && url.Scheme == "http")) ||
            !string.IsNullOrEmpty(url.Query) || !string.IsNullOrEmpty(url.Fragment) || !string.IsNullOrEmpty(url.UserInfo))
            throw new InvalidOperationException("AccountEmail:ClientBaseUrl requires HTTPS (loopback HTTP in Development only) and no query, fragment or credentials.");

        if (isIsolatedDemo && DeliveryEnabled)
            throw new InvalidOperationException("Real email is forbidden in the isolated public demo.");
        if (Provider != GmailProvider) return;
        if (Gmail.SmtpPort is not (465 or 587))
            throw new InvalidOperationException("AccountEmail:Gmail:SmtpPort must be 465 (implicit TLS) or 587 (required STARTTLS).");
        if (DeliveryEnabled && !Gmail.ApplicationPasswordRotationAcknowledged)
            throw new InvalidOperationException("Before enabling Gmail delivery, revoke the previously exposed application password and acknowledge saving a replacement through the local setup helper.");
        // Do not allow display names, multiple senders, header control characters or another host.
        Gmail.SenderAddress = Gmail.SenderAddress.Trim();
        if (!TryMailbox(Gmail.SenderAddress, out _) ||
            !Gmail.SenderAddress.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("AccountEmail:Gmail:SenderAddress must be one Gmail address, without a display name.");
        if (string.IsNullOrWhiteSpace(Gmail.SenderName) || Gmail.SenderName.Length > 80 || Gmail.SenderName.Any(char.IsControl))
            throw new InvalidOperationException("AccountEmail:Gmail:SenderName must contain 1-80 characters without control characters.");
        Gmail.AppPassword = string.Concat(Gmail.AppPassword.Where(c => !char.IsWhiteSpace(c)));
        if (Gmail.AppPassword.Length != 16 || Gmail.AppPassword.Any(c => !char.IsAsciiLetterOrDigit(c)))
            throw new InvalidOperationException("A 16-character Gmail application password is required in secret configuration, even when delivery is paused.");
    }

    public static bool TryMailbox(string value, out MailboxAddress? mailbox)
    {
        mailbox = null;
        return !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl) &&
               MailboxAddress.TryParse(value, out mailbox) &&
               string.Equals(mailbox.Address, value, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class GmailAccountEmailOptions
{
    // Both endpoints require TLS. 465 avoids networks that stall SMTP/STARTTLS on 587.
    public int SmtpPort { get; set; } = 465;
    public string SenderAddress { get; set; } = string.Empty;
    public string SenderName { get; set; } = "Ayarla";
    public string AppPassword { get; set; } = string.Empty;
    public bool ApplicationPasswordRotationAcknowledged { get; set; }
}
