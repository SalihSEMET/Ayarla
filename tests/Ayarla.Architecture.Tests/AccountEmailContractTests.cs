using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.WebAPI.Services;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Services;
using MailKit.Net.Smtp;
using MailKit.Security;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace Ayarla.Architecture.Tests;

// Specifications for CI/final verification; not run locally during the development-only phase.
public sealed class AccountEmailContractTests
{
    [Fact]
    public void Protected_challenge_aliases_are_randomized_and_purpose_bound()
    {
        var protector = new SecuritySecretProtector(new EphemeralDataProtectionProvider());
        var id = Guid.NewGuid().ToString("N");
        var first = protector.Protect("password-reset-challenge", id);
        var second = protector.Protect("password-reset-challenge", id);
        var dummy = protector.Protect("password-reset-challenge", Guid.NewGuid().ToString("N"));
        Assert.NotEqual(first, second);
        Assert.Equal(first.Length, dummy.Length);
        Assert.Equal(id, protector.Unprotect("password-reset-challenge", first));
        Assert.DoesNotContain(id, first);
        Assert.Throws<CryptographicException>(() => protector.Unprotect("other-purpose", first));
    }

    [Fact]
    public void Recovery_mail_contains_a_code_but_no_login_token_or_tracking_resource()
    {
        var message = AccountEmailTemplates.Create("recipient@example.test", "password-reset-code", "012345", "https://example.com");
        Assert.Contains("012345", message.Body);
        Assert.Contains("10 dakika", message.Body);
        Assert.Contains("012345", message.HtmlBody);
        Assert.DoesNotContain("token=", message.HtmlBody);
        Assert.DoesNotContain("<img", message.HtmlBody);
        Assert.DoesNotContain("<script", message.HtmlBody);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void Code_email_rejects_missing_or_malformed_codes(string? code) =>
        Assert.Throws<ArgumentException>(() => AccountEmailTemplates.Create("recipient@example.test", "password-reset-code", code, "https://example.com"));

    [Fact]
    public void Verification_mail_uses_the_configured_origin_and_escapes_html()
    {
        var message = AccountEmailTemplates.Create("recipient@example.test", "verify-email", "<&\"", "https://example.com");
        Assert.Contains("https://example.com/account-link?purpose=verify-email", message.Body);
        Assert.Contains("&amp;token=", message.HtmlBody);
        Assert.DoesNotContain("<&\"", message.HtmlBody);
        Assert.Contains("24 saat", message.Body);
    }
    [Fact]
    public void Default_delivery_is_paused() => Assert.False(new AccountEmailOptions().DeliveryEnabled);

    [Theory]
    [InlineData(465, SecureSocketOptions.SslOnConnect)]
    [InlineData(587, SecureSocketOptions.StartTls)]
    public void Gmail_supports_only_explicitly_secure_port_modes(int port, SecureSocketOptions expected)
    {
        var options = GmailOptions();
        options.Gmail.SmtpPort = port;
        options.Validate(isDevelopment: true);
        Assert.Equal(expected, GmailAccountEmailTransport.GetSecureSocketOptions(port));
    }

    [Fact]
    public void Gmail_defaults_to_implicit_tls_465() => Assert.Equal(465, GmailOptions().Gmail.SmtpPort);

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(2525)]
    [InlineData(443)]
    [InlineData(-1)]
    public void Gmail_rejects_insecure_or_arbitrary_ports(int port)
    {
        var options = GmailOptions();
        options.Gmail.SmtpPort = port;
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: true));
        Assert.Throws<InvalidOperationException>(() => GmailAccountEmailTransport.GetSecureSocketOptions(port));
    }

    [Fact]
    public void Transport_failure_diagnostics_do_not_retain_private_exception_details()
    {
        const string privateDetails = "private recipient, credential and SMTP response";
        var cases = new (Exception Exception, string Code)[]
        {
            (new TimeoutException(privateDetails), "smtp-timeout"),
            (new SocketException(), "smtp-network-failed"),
            (new SmtpProtocolException(privateDetails), "smtp-protocol-failed"),
            (new IOException(privateDetails), "smtp-io-failed"),
            (new InvalidOperationException(privateDetails), "delivery-failed")
        };
        foreach (var (exception, code) in cases)
        {
            var result = GmailAccountEmailTransport.ClassifyTransportFailure(exception);
            Assert.Equal(code, result.ErrorCode);
            Assert.False(result.Permanent);
            Assert.Null(result.ProviderPause);
            Assert.Null(result.InnerException);
            Assert.DoesNotContain(privateDetails, result.Message);
        }
    }

    [Fact]
    public void Live_gmail_delivery_requires_password_rotation_acknowledgement()
    {
        var options = GmailOptions();
        options.DeliveryEnabled = true;
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: true));
        options.Gmail.ApplicationPasswordRotationAcknowledged = true;
        options.Validate(isDevelopment: true); // Configuration validation only; no SMTP connection.
    }

    [Fact]
    public void Development_sink_is_never_accepted_in_production()
    {
        var options = new AccountEmailOptions { ClientBaseUrl = "https://example.com" };
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: false));
    }

    [Fact]
    public void Gmail_configuration_requires_application_password_even_when_paused()
    {
        var options = GmailOptions();
        options.Gmail.AppPassword = string.Empty;
        var error = Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: true));
        Assert.DoesNotContain(options.Gmail.SenderAddress, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com/?token=private")]
    [InlineData("https://user:password@example.com")]
    [InlineData("https://example.com/#fragment")]
    public void Recovery_link_base_rejects_unsafe_url(string value)
    {
        var options = GmailOptions();
        options.ClientBaseUrl = value;
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: true));
    }

    [Theory]
    [InlineData("Ayarla <sender@gmail.com>")]
    [InlineData("sender@gmail.com,second@gmail.com")]
    [InlineData("sender@example.com")]
    [InlineData("sender@gmail.com\r\nBcc: victim@example.com")]
    public void Gmail_sender_must_be_one_bare_gmail_address(string sender)
    {
        var options = GmailOptions();
        options.Gmail.SenderAddress = sender;
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: true));
    }

    [Fact]
    public void Gmail_password_group_spaces_are_removed_without_enabling_delivery()
    {
        var options = GmailOptions();
        options.Gmail.AppPassword = string.Join(' ', Enumerable.Repeat(new string('x', 4), 4));
        options.Validate(isDevelopment: false);
        Assert.Equal(16, options.Gmail.AppPassword.Length);
        Assert.False(options.DeliveryEnabled);
    }

    [Fact]
    public async Task Paused_dispatcher_never_touches_database_protector_or_transport()
    {
        using var db = new AppDbContext(new DbContextOptions<AppDbContext>(), new NoTenant());
        var options = new AccountEmailOptions();
        var coordinator = new AccountEmailDispatchCoordinator(db, options, TimeProvider.System);
        var dispatcher = new AccountEmailDispatcher(db, new NeverProtect(), new NeverSend(), options,
            coordinator, TimeProvider.System, NullLogger<AccountEmailDispatcher>.Instance);
        await dispatcher.ProcessAsync(CancellationToken.None);
    }

    [Fact]
    public void Rolling_limits_wait_for_sufficient_attempts_to_age_out()
    {
        var now = DateTime.UtcNow;
        var options = new AccountEmailOptions { AttemptsPerMinute = 2, AttemptsPer24Hours = 3 };
        DateTime[] attempts = [now.AddHours(-20), now.AddHours(-10), now.AddSeconds(-40), now.AddSeconds(-20)];
        Assert.Equal(now.AddHours(14), AccountEmailDispatchCoordinator.CalculateDeferredUntil(now, null, attempts, options));
    }

    [Fact]
    public void Provider_backoff_takes_precedence_over_shorter_minute_limit()
    {
        var now = DateTime.UtcNow;
        var options = new AccountEmailOptions { AttemptsPerMinute = 1 };
        Assert.Equal(now.AddHours(1), AccountEmailDispatchCoordinator.CalculateDeferredUntil(
            now, now.AddHours(1), [now.AddSeconds(-20)], options));
    }

    [Fact]
    public void Quota_rejection_is_not_misclassified_as_permanent_recipient_failure()
    {
        const string response = "5.4.5 quota response with private mailbox details";
        var result = GmailAccountEmailTransport.ClassifyRejection(SmtpErrorCode.RecipientNotAccepted, 550, response);
        Assert.Equal("smtp-provider-quota", result.ErrorCode);
        Assert.Equal(TimeSpan.FromHours(24), result.ProviderPause);
        Assert.False(result.Permanent);
        Assert.DoesNotContain(response, result.Message, StringComparison.Ordinal);
        Assert.Null(result.InnerException);
    }

    [Fact]
    public void Busy_server_response_uses_short_backoff_not_daily_quota_pause()
    {
        var result = GmailAccountEmailTransport.ClassifyRejection(SmtpErrorCode.UnexpectedStatusCode, 421, "4.4.5 Server busy");
        Assert.Equal("smtp-provider-rejected", result.ErrorCode);
        Assert.Equal(TimeSpan.FromMinutes(15), result.ProviderPause);
        Assert.False(result.Permanent);
    }

    [Fact]
    public void Recipient_echo_cannot_trigger_provider_wide_quota_backoff()
    {
        var result = GmailAccountEmailTransport.ClassifyRejection(SmtpErrorCode.RecipientNotAccepted, 550,
            "5.1.1 Unknown mailbox 5.4.5@example.com");
        Assert.Equal("smtp-recipient-rejected", result.ErrorCode);
        Assert.True(result.Permanent);
        Assert.Null(result.ProviderPause);
    }

    private static AccountEmailOptions GmailOptions() => new()
    {
        Provider = AccountEmailOptions.GmailProvider,
        ClientBaseUrl = "https://example.com",
        Gmail = new() { SenderAddress = "sender@gmail.com", AppPassword = new string('x', 16) }
    };

    private sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class NeverSend : IAccountEmailTransport
    {
        public Task DeliverAsync(Guid id, AccountEmailMessage message, CancellationToken ct) =>
            throw new InvalidOperationException("Paused dispatcher attempted delivery.");
    }
    private sealed class NeverProtect : ISecuritySecretProtector
    {
        public string Protect(string purpose, string value) => throw new InvalidOperationException("Unexpected protection.");
        public string Unprotect(string purpose, string value) => throw new InvalidOperationException("Unexpected unprotection.");
    }
}
