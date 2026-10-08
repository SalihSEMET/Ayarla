using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.WebAPI.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Ayarla.Architecture.Tests;

public sealed class AccountEmailHttpIntegrationTests
{
    private const string Password = "Synthetic-email-password!234";
    private const string Replacement = "Synthetic-replacement-password!234";

    [SqlHttpFact]
    public Task Registration_verification_and_code_recovery_use_http_and_durable_outbox() => JourneyAsync(live: false);

    // Explicit operator opt-in only. Three real emails go to the configured sender itself.
    // SMTP acceptance is tested, not inbox delivery. No mailbox read access is requested.
    [GmailLiveFact]
    public Task Live_gmail_accepts_verification_reset_code_and_password_changed_emails() => JourneyAsync(live: true);

    private static async Task JourneyAsync(bool live)
    {
        await using var scenario = await Scenario.CreateAsync(live);
        var auth = await scenario.RegisterAsync();
        await scenario.DispatchAsync();
        await scenario.AssertAcceptedAsync("verify-email");
        var message = scenario.Transport.Accepted.Values.Single();
        var link = new Uri(Regex.Match(message.Body, @"https?://[^\s]+").Value);
        var token = QueryHelpers.ParseQuery(link.Query)["token"].ToString();
        Assert.True(token.Length >= 40, "Verification message must contain a token.");
        var verify = new ConsumeAccountTokenDto { Token = token };
        Assert.Equal(HttpStatusCode.NoContent, (await scenario.Client.PostAsJsonAsync("/api/account-security/verify-email", verify)).StatusCode);
        scenario.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var account = await scenario.Client.GetFromJsonAsync<AccountSecurityDto>("/api/account-security");
        Assert.True(account!.EmailVerified);

        var forgot = await scenario.Client.PostAsJsonAsync("/api/account-security/forgot-password", new ForgotPasswordDto { Email = scenario.Email });
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        var challenge = (await forgot.Content.ReadFromJsonAsync<PasswordResetCodeRequestDto>())!;
        await scenario.DispatchAsync();
        await scenario.AssertAcceptedAsync("password-reset-code");
        await using var check = scenario.Context();
        var codeMessageId = await check.AccountEmailOutbox.Where(x => x.Template == "password-reset-code").Select(x => x.Id).SingleAsync();
        var code = Regex.Match(scenario.Transport.Accepted[codeMessageId].Body, @"(?<![0-9])[0-9]{6}(?![0-9])").Value;
        Assert.True(code.Length == 6, "Recovery message must contain a six-digit code.");
        var wrong = (code[0] == '0' ? "1" : "0") + code[1..];
        Assert.Equal(HttpStatusCode.BadRequest, (await scenario.Client.PostAsJsonAsync("/api/account-security/verify-password-reset-code",
            new VerifyPasswordResetCodeDto { ChallengeId = challenge.ChallengeId, Code = wrong })).StatusCode);
        var codeProof = new VerifyPasswordResetCodeDto { ChallengeId = challenge.ChallengeId, Code = code };
        var proofResponse = await scenario.Client.PostAsJsonAsync("/api/account-security/verify-password-reset-code", codeProof);
        Assert.Equal(HttpStatusCode.OK, proofResponse.StatusCode);
        var grant = (await proofResponse.Content.ReadFromJsonAsync<PasswordResetGrantDto>())!;
        var reset = new ResetPasswordDto { Token = grant.Token, NewPassword = Replacement };
        Assert.Equal(HttpStatusCode.NoContent, (await scenario.Client.PostAsJsonAsync("/api/account-security/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await scenario.Client.PostAsJsonAsync("/api/account-security/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await scenario.Client.GetAsync("/api/account-security")).StatusCode);
        scenario.Client.DefaultRequestHeaders.Authorization = null;
        var login = await scenario.Client.PostAsJsonAsync("/api/auth/login", new LoginDto { Email = scenario.Email, Password = Replacement });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.EmailVerified);
        await scenario.DispatchAsync();
        await scenario.AssertAcceptedAsync("password-changed");
        Assert.Equal(3, scenario.Transport.Accepted.Count);
        Assert.Equal(3, await check.AccountEmailDeliveryAttempts.CountAsync());
        Assert.All(await check.AccountEmailOutbox.AsNoTracking().ToListAsync(), row =>
        {
            Assert.NotNull(row.DeliveredAtUtc);
            Assert.Equal(string.Empty, row.ProtectedPayload);
            Assert.Null(row.LastErrorCode);
        });
    }

    [SqlHttpFact]
    public async Task Timeout_retains_payload_backs_off_and_retry_accepts_only_once()
    {
        await using var scenario = await Scenario.CreateAsync(live: false);
        await scenario.RegisterAsync();
        scenario.Transport.FailNext = true;
        await scenario.DispatchAsync();
        await using (var db = scenario.Context())
        {
            var row = await db.AccountEmailOutbox.SingleAsync();
            Assert.Equal("smtp-timeout", row.LastErrorCode);
            Assert.Equal(1, row.AttemptCount);
            Assert.Null(row.DeliveredAtUtc);
            Assert.Null(row.LeaseExpiresAtUtc);
            Assert.False(row.PermanentlyFailed);
            Assert.NotEmpty(row.ProtectedPayload);
            Assert.True(row.NextAttemptAtUtc > scenario.Clock.GetUtcNow().UtcDateTime);
        }
        await scenario.DispatchAsync(); // Backoff must not consume another attempt.
        Assert.Equal(1, scenario.Transport.CallCount);
        scenario.Clock.Advance(TimeSpan.FromMinutes(3));
        await scenario.DispatchAsync();
        await scenario.AssertAcceptedAsync("verify-email", expectedAttempts: 2);
        await scenario.DispatchAsync();
        Assert.Equal(2, scenario.Transport.CallCount);
        Assert.Single(scenario.Transport.Accepted);
    }

    [SqlHttpFact]
    public async Task Paused_delivery_does_not_claim_or_consume_attempt_budget()
    {
        await using var scenario = await Scenario.CreateAsync(live: false);
        await scenario.RegisterAsync();
        scenario.Options.DeliveryEnabled = false;
        await scenario.DispatchAsync();
        await using var db = scenario.Context();
        var row = await db.AccountEmailOutbox.SingleAsync();
        Assert.Equal(0, row.AttemptCount);
        Assert.Equal(0, await db.AccountEmailDeliveryAttempts.CountAsync());
        Assert.Equal(0, scenario.Transport.CallCount);
        Assert.NotEmpty(row.ProtectedPayload);
    }

    [SqlHttpFact]
    public async Task Expired_verification_is_not_sent_and_retention_clears_its_payload()
    {
        await using var scenario = await Scenario.CreateAsync(live: false);
        await scenario.RegisterAsync();
        scenario.Clock.Advance(TimeSpan.FromHours(25));
        await scenario.DispatchAsync();
        using var scope = scenario.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AccountEmailRetentionJob>().ProcessAsync(CancellationToken.None);
        await using var db = scenario.Context();
        var row = await db.AccountEmailOutbox.SingleAsync();
        Assert.True(row.PermanentlyFailed);
        Assert.Equal("expired", row.LastErrorCode);
        Assert.Equal(string.Empty, row.ProtectedPayload);
        Assert.Equal(0, row.AttemptCount);
        Assert.Equal(0, scenario.Transport.CallCount);
    }

    private sealed class Scenario : IAsyncDisposable
    {
        private const string Prefix = "Ayarla_EmailHttp_";
        private readonly string _connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? throw new InvalidOperationException("SQL test configuration required."))
            { InitialCatalog = Prefix + Guid.NewGuid().ToString("N") }.ConnectionString;
        public AccountEmailOptions Options { get; private set; } = null!;
        public GuardedTransport Transport { get; private set; } = null!;
        public EmailApiFactory Factory { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public MutableClock Clock { get; } = new();
        public string Email => Options.Gmail.SenderAddress;

        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_connection, sql => sql.UseNetTopologySuite()).Options, new NoTenant());

        public static async Task<Scenario> CreateAsync(bool live)
        {
            var scenario = new Scenario();
            try
            {
                scenario.Options = live ? LoadLiveOptions() : new AccountEmailOptions
                {
                    Provider = "Gmail", DeliveryEnabled = true, ClientBaseUrl = "https://example.test",
                    Gmail = new() { SenderAddress = "synthetic-sender@gmail.com", AppPassword = new string('x', 16), ApplicationPasswordRotationAcknowledged = true }
                };
                scenario.Options.Validate(isDevelopment: true);
                scenario.Transport = new GuardedTransport(scenario.Options.Gmail.SenderAddress,
                    live ? new GmailAccountEmailTransport(scenario.Options) : null);
                await using (var db = scenario.Context()) await db.Database.MigrateAsync();
                scenario.Factory = new EmailApiFactory(scenario._connection, scenario.Options, scenario.Transport, scenario.Clock);
                scenario.Client = scenario.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
                using var scope = scenario.Factory.Services.CreateScope();
                var actual = new SqlConnectionStringBuilder(scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString());
                Assert.Equal(new SqlConnectionStringBuilder(scenario._connection).InitialCatalog, actual.InitialCatalog);
                return scenario;
            }
            catch { await scenario.DisposeAsync(); throw; }
        }

        public async Task<AuthResponseDto> RegisterAsync()
        {
            var response = await Client.PostAsJsonAsync("/api/auth/register", new RegisterDto
                { FirstName = "Email", LastName = "Isolated test", Email = Email, Password = Password });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        }

        public async Task DispatchAsync()
        {
            using var scope = Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AccountEmailDispatcher>().ProcessAsync(CancellationToken.None);
        }

        public async Task AssertAcceptedAsync(string template, int expectedAttempts = 1)
        {
            await using var db = Context();
            var row = await db.AccountEmailOutbox.SingleAsync(x => x.Template == template);
            Assert.True(row.DeliveredAtUtc.HasValue, $"{template}: SMTP not accepted; safe status: {row.LastErrorCode ?? "none"}.");
            Assert.Equal(expectedAttempts, row.AttemptCount);
            Assert.Equal(string.Empty, row.ProtectedPayload);
            Assert.Null(row.LeaseExpiresAtUtc);
        }

        public async ValueTask DisposeAsync()
        {
            Client?.Dispose();
            try { if (Factory is not null) await Factory.DisposeAsync(); }
            finally
            {
                Transport?.Accepted.Clear();
                if (Options is not null) Options.Gmail.AppPassword = string.Empty;
                var catalog = new SqlConnectionStringBuilder(_connection).InitialCatalog;
                if (!catalog.StartsWith(Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(catalog[Prefix.Length..], "N", out _))
                    throw new InvalidOperationException("Refusing cleanup of a non-test database.");
                await using var db = Context();
                await db.Database.EnsureDeletedAsync();
            }
        }

        private static AccountEmailOptions LoadLiveOptions()
        {
            var config = new ConfigurationBuilder().AddUserSecrets<AppDbContextFactory>(optional: false).Build();
            try
            {
                var options = config.GetSection(AccountEmailOptions.SectionName).Get<AccountEmailOptions>()!;
                if (options.Provider != "Gmail" || !options.DeliveryEnabled)
                    throw new InvalidOperationException("Live Gmail must be explicitly configured and enabled.");
                return options;
            }
            finally { (config as IDisposable)?.Dispose(); }
        }
    }

    private sealed class GuardedTransport(string sender, IAccountEmailTransport? live) : IAccountEmailTransport
    {
        public Dictionary<Guid, AccountEmailMessage> Accepted { get; } = [];
        public bool FailNext { get; set; }
        public int CallCount { get; private set; }
        public async Task DeliverAsync(Guid id, AccountEmailMessage message, CancellationToken ct)
        {
            if (!string.Equals(message.Recipient, sender, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test transport refuses recipients other than the configured sender.");
            CallCount++;
            if (FailNext) { FailNext = false; throw new AccountEmailDeliveryException("smtp-timeout"); }
            if (live is not null) await live.DeliverAsync(id, message, ct);
            Accepted.Add(id, message);
        }
    }

    private sealed class EmailApiFactory(string connection, AccountEmailOptions options, GuardedTransport transport, TimeProvider clock)
        : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connection,
                ["JwtSettings:SecretKey"] = "synthetic-email-test-signing-key-not-for-production-12345",
                ["AttendanceQr:SigningKey"] = "synthetic-email-test-qr-key-not-for-production-123456789",
                ["AccountEmail:Provider"] = "DevelopmentSink",
                ["AccountEmail:DeliveryEnabled"] = "false",
                ["AccountEmail:ClientBaseUrl"] = "https://example.test"
            }));
            return base.CreateHost(builder);
        }
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.RemoveAll<TimeProvider>(); services.AddSingleton(clock);
                services.RemoveAll<AccountEmailOptions>(); services.AddSingleton(options);
                services.RemoveAll<IAccountEmailTransport>(); services.AddSingleton<IAccountEmailTransport>(transport);
            });
        }
    }
    private sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class MutableClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }
}

public sealed class GmailLiveFactAttribute : FactAttribute
{
    public GmailLiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AYARLA_TEST_GMAIL_LIVE") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")))
            Skip = "Explicit AYARLA_TEST_GMAIL_LIVE=1 and AYARLA_TEST_SQLSERVER are required; sends three emails to the configured sender only.";
    }
}
