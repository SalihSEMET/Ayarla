using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Identity;

public class IdentityDomainTests
{
    [Fact]
    public void Entities_use_time_ordered_version_7_identifiers()
    {
        var tenant = Tenant.Create("Ayarla Salon", "ayarla-salon");

        Assert.Equal(7, tenant.Id.Version);
    }

    [Fact]
    public void Tenant_role_requires_tenant_scope()
    {
        var userId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() =>
            UserRoleAssignment.Create(userId, UserRole.BusinessOwner));
    }

    [Fact]
    public void Platform_role_rejects_tenant_scope()
    {
        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() =>
            UserRoleAssignment.Create(userId, UserRole.Customer, tenantId));
    }

    [Fact]
    public void Role_assignment_rejects_unknown_role()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UserRoleAssignment.Create(Guid.CreateVersion7(), (UserRole)999));
    }

    [Fact]
    public void Rotating_session_revokes_current_token_and_records_replacement()
    {
        var now = DateTime.UtcNow;
        var session = AuthSession.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new string('A', 64),
            now.AddDays(30));
        var refreshAttemptId = Guid.CreateVersion7();

        session.Rotate(now, new string('B', 64), refreshAttemptId);

        Assert.False(session.IsUsable(now.AddSeconds(1)));
        Assert.Equal(now, session.RevokedAtUtc);
        Assert.Equal("Rotated", session.RevocationReason);
        Assert.Equal(new string('B', 64), session.ReplacedByTokenHash);
        Assert.Equal(refreshAttemptId, session.RefreshAttemptId);
    }

    [Fact]
    public void Rotating_session_requires_a_refresh_attempt_id()
    {
        var now = DateTime.UtcNow;
        var session = AuthSession.Create(
            Guid.CreateVersion7(),
            tenantId: null,
            new string('A', 64),
            now.AddDays(30));

        Assert.Throws<ArgumentException>(() =>
            session.Rotate(now, new string('B', 64), Guid.Empty));
    }
}
