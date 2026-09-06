using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ayarla.Infrastructure.Tests.Services;

public sealed class AppointmentLifecycleValidationTests
{
    [Fact]
    public void Lifecycle_options_have_safe_operational_defaults()
    {
        var options = new AppointmentLifecycleOptions();

        Assert.Equal(720, options.PendingApprovalSlaMinutes);
        Assert.Equal(120, options.CustomerCancellationCutoffMinutes);
        Assert.Equal(100, options.ExpiryBatchSize);
    }

    [Theory]
    [InlineData(AppointmentLifecycleAction.Reject, null)]
    [InlineData(AppointmentLifecycleAction.Reject, "no")]
    [InlineData(AppointmentLifecycleAction.Approve, "Approval does not accept a note.")]
    public async Task Staff_transition_reason_contract_is_validated_before_storage_access(
        AppointmentLifecycleAction action,
        string? reason)
    {
        await using var context = CreateContext(Guid.CreateVersion7());
        var manager = CreateLifecycleManager(context);

        await Assert.ThrowsAsync<RequestValidationException>(() => manager.TransitionAsync(
            Guid.CreateVersion7(),
            isOwner: true,
            Guid.CreateVersion7(),
            new AppointmentLifecycleTransitionDto { Action = action, Reason = reason }));
    }

    [Fact]
    public async Task Staff_transition_requires_a_tenant_context_before_storage_access()
    {
        await using var context = CreateContext(tenantId: null);
        var manager = CreateLifecycleManager(context);

        await Assert.ThrowsAsync<ForbiddenException>(() => manager.TransitionAsync(
            Guid.CreateVersion7(),
            isOwner: true,
            Guid.CreateVersion7(),
            new AppointmentLifecycleTransitionDto
            {
                Action = AppointmentLifecycleAction.Approve
            }));
    }

    [Fact]
    public async Task Customer_cancellation_reason_is_validated_before_storage_access()
    {
        await using var context = CreateContext(tenantId: null);
        var manager = new AppointmentManager(
            context,
            TimeProvider.System,
            new AppointmentLifecycleOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.CancelCustomerAppointmentAsync(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                new CancelCustomerAppointmentDto { Reason = "  x  " }));
    }

    [Fact]
    public async Task Booking_requires_a_nonempty_idempotency_key_before_storage_access()
    {
        await using var context = CreateContext(tenantId: null);
        var manager = new AppointmentManager(
            context,
            TimeProvider.System,
            new AppointmentLifecycleOptions());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.CreateAppointmentAsync(
                Guid.CreateVersion7(),
                new CreateAppointmentDto
                {
                    BookingRequestId = Guid.Empty,
                    BusinessId = Guid.CreateVersion7(),
                    EmployeeId = Guid.CreateVersion7(),
                    EmployeeServiceId = Guid.CreateVersion7(),
                    StartAt = DateTimeOffset.UtcNow.AddDays(1)
                }));
    }

    private static AppointmentLifecycleManager CreateLifecycleManager(AppDbContext context) => new(
        context,
        new AppointmentLifecycleOptions(),
        new AppointmentNoShowOptions(),
        new NoOpReminderScheduleService(),
        new NoOpPushNotificationGateway(),
        new SecurityAuditWriter(context),
        TimeProvider.System,
        NullLogger<AppointmentLifecycleManager>.Instance);

    private static AppDbContext CreateContext(Guid? tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().Options;
        return new AppDbContext(options, new TestTenantService(tenantId));
    }

    private sealed class TestTenantService : ITenantService
    {
        private readonly Guid? _tenantId;

        public TestTenantService(Guid? tenantId)
        {
            _tenantId = tenantId;
        }

        public Guid? GetTenantId() => _tenantId;
    }

    private sealed class NoOpReminderScheduleService : IAppointmentReminderScheduleService
    {
        public Task TryScheduleAsync(
            IReadOnlyCollection<Guid> reminderIds,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ReconcileAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class NoOpPushNotificationGateway : IUserPushNotificationGateway
    {
        public Task SendAsync(
            UserPushNotification notification,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
