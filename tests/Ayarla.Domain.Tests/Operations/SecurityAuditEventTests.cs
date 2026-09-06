using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class SecurityAuditEventTests
{
    [Fact]
    public void Event_type_values_are_stable_for_persistence()
    {
        Assert.Equal(
            1,
            (int)SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor);
        Assert.Equal(
            2,
            (int)SecurityAuditEventType.AppointmentLifecycleTransitionRejected);
    }

    [Fact]
    public void Create_records_a_normalized_immutable_security_event()
    {
        var occurredAtUtc = new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);

        var auditEvent = SecurityAuditEvent.Create(
            Guid.CreateVersion7(),
            SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor,
            Guid.CreateVersion7(),
            " Appointment ",
            Guid.CreateVersion7(),
            " privileged_tenant_actor ",
            " Review creation was rejected. ",
            occurredAtUtc);

        Assert.Equal("Appointment", auditEvent.TargetEntityType);
        Assert.Equal("privileged_tenant_actor", auditEvent.ReasonCode);
        Assert.Equal("Review creation was rejected.", auditEvent.Summary);
        Assert.Equal(occurredAtUtc, auditEvent.OccurredAtUtc);
        Assert.All(
            typeof(SecurityAuditEvent).GetProperties(),
            property => Assert.False(property.SetMethod?.IsPublic ?? false));
    }

    [Fact]
    public void Create_rejects_invalid_classification_or_non_utc_time()
    {
        var tenantId = Guid.CreateVersion7();
        var actorUserId = Guid.CreateVersion7();
        var targetId = Guid.CreateVersion7();
        var occurredAtUtc = new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);

        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.Create(
            tenantId,
            SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor,
            actorUserId,
            "Appointment",
            targetId,
            "request contained: customer@example.com",
            "Rejected.",
            occurredAtUtc));
        Assert.Throws<ArgumentException>(() => SecurityAuditEvent.Create(
            tenantId,
            SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor,
            actorUserId,
            "Appointment",
            targetId,
            "privileged_tenant_actor",
            "Rejected.",
            DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Local)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SecurityAuditEvent.Create(
            tenantId,
            (SecurityAuditEventType)999,
            actorUserId,
            "Appointment",
            targetId,
            "privileged_tenant_actor",
            "Rejected.",
            occurredAtUtc));
    }
}
