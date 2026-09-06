using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.EmployeeSchedule;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Attendance;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Services;

public sealed class EmployeeOperationsExceptionMappingTests
{
    [Fact]
    public async Task Tenant_scoped_employee_services_require_a_tenant_context()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new EmployeeService(context, TimeProvider.System)
                .CreateEmployeeAsync(new CreateEmployeeDto()));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new EmployeeServiceManager(context, TimeProvider.System)
                .AddServiceAsync(new CreateEmployeeServiceDto()));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new EmployeeScheduleManager(context, TimeProvider.System).AddScheduleAsync(
                new CreateEmployeeScheduleDto()));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new AnalyticsManager(context).GetGeneralStatsAsync(DateTime.UtcNow, DateTime.UtcNow));
    }

    [Fact]
    public async Task Employee_and_attendance_user_guards_use_request_validation()
    {
        await using var context = CreateContext();
        var attendance = new AttendanceManager(
            context,
            new StubAttendanceQrTokenProvider(),
            TimeProvider.System);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new EmployeePortalService(
                    context,
                    new AppointmentLifecycleOptions(),
                    new AppointmentNoShowOptions(),
                    TimeProvider.System)
                .GetProfileAsync(Guid.Empty));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            attendance.ScanAsync(Guid.Empty, "token"));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            attendance.GetMyShiftsAsync(Guid.Empty, localDate: null));
    }

    [Fact]
    public async Task Employee_operation_identifiers_and_schedule_windows_use_request_validation()
    {
        await using var context = CreateContext(Guid.CreateVersion7());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new EmployeeServiceManager(context, TimeProvider.System).AddServiceAsync(
                new CreateEmployeeServiceDto { EmployeeId = Guid.Empty }));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            new EmployeeScheduleManager(context, TimeProvider.System).AddScheduleAsync(
                new CreateEmployeeScheduleDto
                {
                    EmployeeId = Guid.CreateVersion7(),
                    StartsAt = new TimeOnly(17, 0),
                    EndsAt = new TimeOnly(9, 0)
                }));
    }

    [Fact]
    public async Task Invalid_attendance_tokens_use_request_validation()
    {
        await using var context = CreateContext(Guid.CreateVersion7());
        var attendance = new AttendanceManager(
            context,
            new StubAttendanceQrTokenProvider(),
            TimeProvider.System);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            attendance.ScanAsync(Guid.CreateVersion7(), "invalid-token"));
    }

    [Fact]
    public async Task Push_device_unregistration_guard_uses_request_validation()
    {
        await using var context = CreateContext();
        var service = new PushDeviceService(context, TimeProvider.System);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.UnregisterAsync(Guid.CreateVersion7(), " "));
    }

    private static AppDbContext CreateContext(Guid? tenantId = null)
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

    private sealed class StubAttendanceQrTokenProvider : IAttendanceQrTokenProvider
    {
        public int RefreshIntervalSeconds => 30;

        public AttendanceQrTokenResult Issue(Guid businessId) =>
            throw new NotSupportedException();

        public AttendanceQrTokenResult Validate(string token) =>
            throw new InvalidOperationException("Attendance QR token is invalid or expired.");
    }
}
