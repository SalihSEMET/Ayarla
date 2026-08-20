using Ayarla.Infrastructure.Attendance;

namespace Ayarla.Infrastructure.Tests.Attendance;

public sealed class HmacAttendanceQrTokenProviderTests
{
    private static readonly DateTimeOffset Now = new(
        2030,
        1,
        1,
        8,
        0,
        17,
        TimeSpan.Zero);

    [Fact]
    public void Issued_token_is_tenant_catalog_bound_and_short_lived()
    {
        var timeProvider = new MutableTimeProvider(Now);
        var provider = CreateProvider(timeProvider);
        var businessId = Guid.CreateVersion7();

        var issued = provider.Issue(businessId);
        var validated = provider.Validate(issued.Token);

        Assert.Equal(businessId, validated.BusinessId);
        Assert.Equal(issued.TokenId, validated.TokenId);
        Assert.Equal(new DateTimeOffset(2030, 1, 1, 8, 0, 0, TimeSpan.Zero), validated.IssuedAtUtc);
        Assert.Equal(validated.IssuedAtUtc.AddSeconds(45), validated.ExpiresAtUtc);
    }

    [Fact]
    public void Tampered_and_expired_tokens_are_rejected()
    {
        var timeProvider = new MutableTimeProvider(Now);
        var provider = CreateProvider(timeProvider);
        var token = provider.Issue(Guid.CreateVersion7()).Token;
        var replacement = token[0] == 'A' ? 'B' : 'A';
        var tampered = replacement + token[1..];

        Assert.Throws<InvalidOperationException>(() => provider.Validate(tampered));

        timeProvider.UtcNow = Now.AddSeconds(46);
        Assert.Throws<InvalidOperationException>(() => provider.Validate(token));
    }

    private static HmacAttendanceQrTokenProvider CreateProvider(TimeProvider timeProvider) =>
        new(
            new AttendanceQrOptions
            {
                SigningKey = "phase-four-attendance-test-signing-key-2026",
                RefreshIntervalSeconds = 30,
                TokenLifetimeSeconds = 45,
                AllowedClockSkewSeconds = 5
            },
            timeProvider);

    private sealed class MutableTimeProvider : TimeProvider
    {
        public MutableTimeProvider(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
