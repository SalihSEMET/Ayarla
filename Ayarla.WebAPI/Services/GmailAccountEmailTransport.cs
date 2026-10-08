using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Ayarla.WebAPI.Services;

// These exceptions deliberately contain no SMTP response, email address or credentials.
public sealed class AccountEmailDeliveryException(string errorCode, bool permanent = false,
    TimeSpan? providerPause = null) : Exception("Account email delivery could not complete.")
{
    public string ErrorCode { get; } = errorCode;
    public bool Permanent { get; } = permanent;
    public TimeSpan? ProviderPause { get; } = providerPause;
}

public sealed partial class GmailAccountEmailTransport(AccountEmailOptions options) : IAccountEmailTransport
{
    public async Task DeliverAsync(Guid messageId, AccountEmailMessage message, CancellationToken ct)
    {
        if (!options.DeliveryEnabled || options.Provider != AccountEmailOptions.GmailProvider)
            throw new InvalidOperationException("Gmail delivery is not enabled.");
        if (!AccountEmailOptions.TryMailbox(message.Recipient, out var recipient))
            throw new AccountEmailDeliveryException("invalid-recipient", permanent: true);

        var sender = options.Gmail.SenderAddress;
        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(options.Gmail.SenderName, sender));
        mime.To.Add(recipient!);
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.Body, HtmlBody = message.HtmlBody }.ToMessageBody();
        // Stable over retries; SMTP still cannot guarantee exactly-once delivery.
        mime.MessageId = $"{messageId:N}@{sender[(sender.LastIndexOf('@') + 1)..]}";
        using var client = new SmtpClient { Timeout = 15000 };
        // No protocol logger, certificate-validation override or opportunistic TLS fallback.
        try
        {
            await client.ConnectAsync("smtp.gmail.com", options.Gmail.SmtpPort,
                GetSecureSocketOptions(options.Gmail.SmtpPort), ct);
            await client.AuthenticateAsync(sender, options.Gmail.AppPassword, ct);
            await client.SendAsync(mime, ct);
            // Successful DATA acceptance is the boundary. Dispose closes the socket; a failed
            // QUIT must not turn an accepted message into another outbox retry.
        }
        catch (MailKit.Security.AuthenticationException)
        {
            throw new AccountEmailDeliveryException("smtp-auth-rejected", providerPause: TimeSpan.FromHours(1));
        }
        catch (SmtpCommandException exception)
        {
            throw ClassifyRejection(exception.ErrorCode, (int)exception.StatusCode, exception.Message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is TimeoutException or SslHandshakeException or
            SocketException or SmtpProtocolException or IOException)
        {
            throw ClassifyTransportFailure(exception);
        }
    }

    public static SecureSocketOptions GetSecureSocketOptions(int port) => port switch
    {
        465 => SecureSocketOptions.SslOnConnect,
        587 => SecureSocketOptions.StartTls,
        _ => throw new InvalidOperationException("Only Gmail TLS ports 465 and 587 are supported.")
    };

    public static AccountEmailDeliveryException ClassifyTransportFailure(Exception exception) => new(exception switch
    {
        TimeoutException => "smtp-timeout",
        SslHandshakeException => "smtp-tls-failed",
        SocketException => "smtp-network-failed",
        SmtpProtocolException => "smtp-protocol-failed",
        IOException => "smtp-io-failed",
        _ => "delivery-failed"
    });

    public static AccountEmailDeliveryException ClassifyRejection(SmtpErrorCode errorCode, int statusCode, string response)
    {
        // Inspect a standardized enhanced status in memory only. Never persist the response.
        if (QuotaStatus().IsMatch(response))
            return new("smtp-provider-quota", providerPause: TimeSpan.FromHours(24));
        if (errorCode == SmtpErrorCode.RecipientNotAccepted && statusCode is >= 500 and < 600)
            return new("smtp-recipient-rejected", permanent: true);
        return new("smtp-provider-rejected", providerPause:
            statusCode is >= 500 and < 600 ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(15));
    }

    // Match the leading status, not a code-like substring in an echoed recipient address.
    [GeneratedRegex(@"\A(?:[245][0-9]{2}[- \t]+)?5\.4\.5(?:[ \t\r\n]|$)", RegexOptions.CultureInvariant)]
    private static partial Regex QuotaStatus();
}
