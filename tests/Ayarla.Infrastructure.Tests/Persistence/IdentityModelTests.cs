using Ayarla.Application.Interfaces;
using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ayarla.Infrastructure.Tests.Persistence;

public class IdentityModelTests
{
    [Fact]
    public void User_identity_has_no_legacy_single_role_or_tenant_fields()
    {
        Assert.Null(typeof(AppUser).GetProperty("Role"));
        Assert.Null(typeof(AppUser).GetProperty("TenantId"));
    }

    [Fact]
    public void Businesses_and_tenants_have_no_subscription_tiers()
    {
        Assert.Null(typeof(Business).GetProperty("SubscriptionPlan"));
        Assert.Null(typeof(Tenant).GetProperty("SubscriptionPlan"));
        Assert.Null(typeof(Business).Assembly.GetType("Ayarla.Domain.Enums.SubscriptionPlan"));
    }

    [Fact]
    public void Global_and_tenant_roles_have_separate_unique_indexes()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(UserRoleAssignment));

        Assert.NotNull(entityType);

        var indexes = entityType.GetIndexes().ToList();
        var tenantIndex = Assert.Single(indexes, index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["UserId", "TenantId", "Role"]));
        var globalIndex = Assert.Single(indexes, index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["UserId", "Role"]));

        Assert.True(tenantIndex.IsUnique);
        Assert.Equal("[TenantId] IS NOT NULL", tenantIndex.GetFilter());
        Assert.True(globalIndex.IsUnique);
        Assert.Equal("[TenantId] IS NULL", globalIndex.GetFilter());
    }

    [Fact]
    public void Refresh_sessions_use_database_managed_concurrency_tokens()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(AuthSession));
        var rowVersion = entityType?.FindProperty(nameof(AuthSession.RowVersion));
        var refreshAttemptId = entityType?.FindProperty(nameof(AuthSession.RefreshAttemptId));

        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.NotNull(refreshAttemptId);
        Assert.True(refreshAttemptId.IsNullable);
    }

    [Fact]
    public void Push_devices_are_user_owned_concurrency_safe_and_uniquely_active()
    {
        using var context = CreateContext();
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var device = designTimeModel.FindEntityType(typeof(DevicePushToken));

        Assert.NotNull(device);
        Assert.Equal("dbo", device.GetSchema());
        Assert.True(device.FindProperty(nameof(DevicePushToken.RowVersion))?.IsConcurrencyToken);
        Assert.Contains(device.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_DevicePushTokens_Platform");
        Assert.All(device.GetIndexes().Where(index => index.IsUnique), index =>
            Assert.Equal("[IsActive] = 1", index.GetFilter()));
        Assert.Contains(device.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(AppUser));
    }

    [Fact]
    public void Operational_entities_are_required_tenant_rows_in_ops_schema()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var operationalEntities = context.Model.GetEntityTypes()
            .Where(entity => typeof(ITenantOwned).IsAssignableFrom(entity.ClrType))
            .ToList();

        Type[] expectedTypes = [typeof(Appointment), typeof(AppointmentMove), typeof(AppointmentReminder),
            typeof(AppointmentStatusHistory), typeof(AttendanceScan), typeof(AttendanceShift),
            typeof(AvailabilityException), typeof(ChatMessage), typeof(Conversation), typeof(Employee),
            typeof(EmployeeQueuePolicy), typeof(EmployeeSchedule), typeof(EmployeeService), typeof(QueueEntry),
            typeof(Review), typeof(SecurityAuditEvent), typeof(WeeklyScheduleDay), typeof(WeeklyScheduleTemplate)];
        Assert.Equal(expectedTypes.OrderBy(type => type.FullName),
            operationalEntities.Select(entity => entity.ClrType).OrderBy(type => type.FullName));
        Assert.All(operationalEntities, entity =>
        {
            Assert.Equal("ops", entity.GetSchema());
            Assert.False(entity.FindProperty(nameof(ITenantOwned.TenantId))?.IsNullable);
            Assert.NotEmpty(entity.GetDeclaredQueryFilters());
        });
    }

    [Fact]
    public void Operational_foreign_keys_include_tenant_boundary()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var service = context.Model.FindEntityType(typeof(EmployeeService));
        var appointment = context.Model.FindEntityType(typeof(Appointment));

        Assert.NotNull(service);
        Assert.NotNull(appointment);
        Assert.Contains(service.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(Employee) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeId"]));
        Assert.Contains(appointment.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(EmployeeService) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeServiceId"]));
    }

    [Fact]
    public void Runtime_model_no_longer_exposes_dynamic_schema_selection()
    {
        Assert.Null(typeof(AppDbContext).GetProperty("TenantSchema"));
        Assert.Null(typeof(AppDbContext).Assembly.GetType(
            "Ayarla.Infrastructure.Persistence.Contexts.TenantModelCacheKeyFactory"));
    }

    [Fact]
    public void Employee_profiles_link_users_and_service_approval_is_database_constrained()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var employee = designTimeModel.FindEntityType(typeof(Employee));
        var service = designTimeModel.FindEntityType(typeof(EmployeeService));

        Assert.NotNull(employee);
        Assert.NotNull(service);
        Assert.Null(employee.FindProperty("Email"));
        Assert.Null(employee.FindProperty("FirstName"));
        Assert.Contains(employee.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(AppUser) &&
            foreignKey.Properties.Select(property => property.Name).SequenceEqual(["UserId"]));
        Assert.Contains(service.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_EmployeeServices_ApprovalState");
        Assert.Contains(service.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_EmployeeServices_ProposalTiming");
    }

    [Fact]
    public void Booking_model_enforces_schedule_and_appointment_invariants()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var business = designTimeModel.FindEntityType(typeof(Business));
        var appointment = designTimeModel.FindEntityType(typeof(Appointment));
        var history = designTimeModel.FindEntityType(typeof(AppointmentStatusHistory));
        var schedule = designTimeModel.FindEntityType(typeof(EmployeeSchedule));
        var user = designTimeModel.FindEntityType(typeof(AppUser));

        Assert.NotNull(business);
        Assert.NotNull(appointment);
        Assert.NotNull(history);
        Assert.NotNull(schedule);
        Assert.NotNull(user);
        Assert.Equal(
            typeof(long),
            user.FindProperty(nameof(AppUser.AppointmentBookingRevision))?.ClrType);
        Assert.Equal(100, business.FindProperty(nameof(Business.TimeZoneId))?.GetMaxLength());
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_TimeRange");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_Status");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_ApprovalDeadline");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_StatusReason");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_StatusReasonNote");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_StatusChangedAt");
        Assert.Contains(appointment.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Appointments_TotalPrice");
        Assert.True(appointment.FindProperty(nameof(Appointment.RowVersion))?.IsConcurrencyToken);
        Assert.True(appointment.FindProperty(nameof(Appointment.BookingRequestId))?.IsNullable);
        Assert.Contains(appointment.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeId", "StartAtUtc"]));
        Assert.Contains(appointment.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["CustomerId", "StartAtUtc"]));
        var bookingRequestIndex = Assert.Single(appointment.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["CustomerId", "BookingRequestId"]));
        Assert.True(bookingRequestIndex.IsUnique);
        Assert.Equal("[BookingRequestId] IS NOT NULL", bookingRequestIndex.GetFilter());
        Assert.Contains(history.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentStatusHistories_Status");
        Assert.Contains(history.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentStatusHistories_Actor");
        Assert.Contains(history.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentStatusHistories_Reason");
        Assert.Contains(history.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentStatusHistories_ReasonNote");
        Assert.Contains(history.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(Appointment) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "AppointmentId"]));
        Assert.Contains(history.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "AppointmentId", "ChangedAtUtc", "Id"]));
        Assert.Contains(schedule.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_EmployeeSchedules_TimeRange");

        var scheduleIndex = Assert.Single(schedule.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeId", "WorkDate", "StartsAt"]));
        Assert.True(scheduleIndex.IsUnique);
        Assert.Equal("[IsActive] = 1", scheduleIndex.GetFilter());
    }

    [Fact]
    public void Security_audit_events_are_tenant_scoped_immutable_and_indexed()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var auditEvent = designTimeModel.FindEntityType(typeof(SecurityAuditEvent));

        Assert.NotNull(auditEvent);
        Assert.Equal("ops", auditEvent.GetSchema());
        Assert.Equal("SecurityAuditEvents", auditEvent.GetTableName());
        Assert.Null(auditEvent.FindProperty("IsActive"));
        Assert.Null(auditEvent.FindProperty("UpdatedAt"));
        Assert.Equal(
            SecurityAuditEvent.TargetEntityTypeMaxLength,
            auditEvent.FindProperty(nameof(SecurityAuditEvent.TargetEntityType))?.GetMaxLength());
        Assert.Equal(
            SecurityAuditEvent.ReasonCodeMaxLength,
            auditEvent.FindProperty(nameof(SecurityAuditEvent.ReasonCode))?.GetMaxLength());
        Assert.Equal(
            SecurityAuditEvent.SummaryMaxLength,
            auditEvent.FindProperty(nameof(SecurityAuditEvent.Summary))?.GetMaxLength());
        Assert.Contains(auditEvent.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_SecurityAuditEvents_EventType");
        Assert.Contains(auditEvent.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_SecurityAuditEvents_TargetEntityType");
        Assert.Contains(auditEvent.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_SecurityAuditEvents_ReasonCode");
        Assert.Contains(auditEvent.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_SecurityAuditEvents_Summary");
        Assert.Contains(auditEvent.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(Tenant) &&
            foreignKey.Properties.Select(property => property.Name).SequenceEqual(["TenantId"]));
        Assert.Contains(auditEvent.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(AppUser) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["ActorUserId"]));
        Assert.Contains(auditEvent.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EventType", "OccurredAtUtc"]));
        Assert.Contains(auditEvent.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual([
                    "TenantId",
                    "TargetEntityType",
                    "TargetEntityId",
                    "OccurredAtUtc"
                ]));
        Assert.NotEmpty(auditEvent.GetDeclaredQueryFilters());
    }

    [Fact]
    public void Marketplace_catalog_uses_geography_and_constrained_opening_hours()
    {
        using var context = CreateContext();
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var business = designTimeModel.FindEntityType(typeof(Business));
        var openingHour = designTimeModel.FindEntityType(typeof(BusinessOpeningHour));

        Assert.NotNull(business);
        Assert.NotNull(openingHour);
        Assert.Equal("geography", business.FindProperty(nameof(Business.Location))?.GetColumnType());
        Assert.Null(business.FindProperty("AvarageRating"));
        Assert.Contains(business.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Businesses_LocationSrid");
        Assert.Contains(business.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_Businesses_Rating");

        var tenantIndex = Assert.Single(business.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual(["TenantId"]));
        Assert.True(tenantIndex.IsUnique);
        Assert.Contains(openingHour.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_BusinessOpeningHours_State");
        Assert.Contains(openingHour.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_BusinessOpeningHours_DayOfWeek");
    }

    [Fact]
    public void Attendance_model_enforces_open_shift_and_token_redemption_invariants()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var shift = designTimeModel.FindEntityType(typeof(AttendanceShift));
        var scan = designTimeModel.FindEntityType(typeof(AttendanceScan));

        Assert.NotNull(shift);
        Assert.NotNull(scan);
        Assert.Contains(shift.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AttendanceShifts_TimeRange");
        Assert.Contains(scan.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AttendanceScans_Action");

        var openShiftIndex = Assert.Single(shift.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeId"]));
        Assert.True(openShiftIndex.IsUnique);
        Assert.Equal("[CheckedOutAtUtc] IS NULL AND [IsActive] = 1", openShiftIndex.GetFilter());

        var tokenIndex = Assert.Single(scan.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeId", "TokenId"]));
        Assert.True(tokenIndex.IsUnique);
    }

    [Fact]
    public void Chat_model_enforces_tenant_conversations_and_idempotent_messages()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var conversation = designTimeModel.FindEntityType(typeof(Conversation));
        var message = designTimeModel.FindEntityType(typeof(ChatMessage));

        Assert.NotNull(conversation);
        Assert.NotNull(message);
        Assert.Contains(message.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_ChatMessages_Body");

        var customerIndex = Assert.Single(conversation.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "CustomerId"]));
        Assert.True(customerIndex.IsUnique);

        var idempotencyIndex = Assert.Single(message.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "ConversationId", "ClientMessageId"]));
        Assert.True(idempotencyIndex.IsUnique);
        Assert.Contains(message.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(Conversation) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "ConversationId"]));
    }

    [Fact]
    public void Reminder_model_is_concurrency_safe_tenant_owned_and_idempotent()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var reminder = designTimeModel.FindEntityType(typeof(AppointmentReminder));

        Assert.NotNull(reminder);
        Assert.Contains(reminder.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentReminders_Status");
        Assert.Contains(reminder.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_AppointmentReminders_DeliveryState");
        Assert.True(reminder.FindProperty(nameof(AppointmentReminder.RowVersion))?.IsConcurrencyToken);

        var appointmentIndex = Assert.Single(reminder.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "AppointmentId", "Type", "ScheduleRevision"]));
        Assert.True(appointmentIndex.IsUnique);
        Assert.False(reminder.FindProperty(nameof(AppointmentReminder.ScheduleRevision))?.IsNullable);
        Assert.Contains(reminder.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(Appointment) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "AppointmentId"]));
    }

    [Fact]
    public void Queue_model_enforces_service_policy_capacity_and_active_customer_invariants()
    {
        using var context = CreateContext(Guid.CreateVersion7());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var policy = designTimeModel.FindEntityType(typeof(EmployeeQueuePolicy));
        var entry = designTimeModel.FindEntityType(typeof(QueueEntry));

        Assert.NotNull(policy);
        Assert.NotNull(entry);
        Assert.Contains(policy.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_EmployeeQueuePolicies_Capacity");
        Assert.True(policy.FindProperty(nameof(EmployeeQueuePolicy.RowVersion))?.IsConcurrencyToken);

        var policyIndex = Assert.Single(policy.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeServiceId"]));
        Assert.True(policyIndex.IsUnique);
        Assert.Contains(entry.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_QueueEntries_Status");
        Assert.Contains(entry.GetCheckConstraints(), constraint =>
            constraint.Name == "CK_QueueEntries_Lifecycle");
        Assert.True(entry.FindProperty(nameof(QueueEntry.RowVersion))?.IsConcurrencyToken);

        var customerIndex = Assert.Single(entry.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual([
                    "TenantId",
                    "EmployeeServiceId",
                    "QueueDate",
                    "CustomerId"
                ]));
        Assert.True(customerIndex.IsUnique);
        Assert.Equal("[Status] IN (1, 2, 3) AND [IsActive] = 1", customerIndex.GetFilter());
        Assert.Contains(entry.GetForeignKeys(), foreignKey =>
            foreignKey.PrincipalEntityType.ClrType == typeof(EmployeeQueuePolicy) &&
            foreignKey.Properties.Select(property => property.Name)
                .SequenceEqual(["TenantId", "EmployeeQueuePolicyId"]));
    }

    private static AppDbContext CreateContext(Guid? tenantId = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=AyarlaTests;Trusted_Connection=True;TrustServerCertificate=True",
                sqlServer => sqlServer.UseNetTopologySuite())
            .Options;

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
}
