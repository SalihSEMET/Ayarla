using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService,
        IDemoWorkspace? demoWorkspace = null)
        : base(options)
    {
        _tenantId = tenantService.GetTenantId();
        DemoWorkspace = demoWorkspace;
    }

    private Guid? _tenantId;
    private bool _demoTenantBound;
    public Guid? TenantId => _tenantId;
    public IDemoWorkspace? DemoWorkspace { get; }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<BusinessOpeningHour> BusinessOpeningHours => Set<BusinessOpeningHour>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<DevicePushToken> DevicePushTokens => Set<DevicePushToken>();

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeService> EmployeeServices => Set<EmployeeService>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentStatusHistory> AppointmentStatusHistories =>
        Set<AppointmentStatusHistory>();
    public DbSet<SecurityAuditEvent> SecurityAuditEvents => Set<SecurityAuditEvent>();
    public DbSet<EmployeeSchedule> EmployeeSchedules => Set<EmployeeSchedule>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<AttendanceShift> AttendanceShifts => Set<AttendanceShift>();
    public DbSet<AttendanceScan> AttendanceScans => Set<AttendanceScan>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<AppointmentReminder> AppointmentReminders => Set<AppointmentReminder>();
    public DbSet<EmployeeQueuePolicy> EmployeeQueuePolicies => Set<EmployeeQueuePolicy>();
    public DbSet<QueueEntry> QueueEntries => Set<QueueEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("dbo");
        ConfigurePlatformModel(modelBuilder);
        ConfigureOperationalModel(modelBuilder);
        ConfigureNotificationModel(modelBuilder);
        ConfigureIdentityTrustModel(modelBuilder);
        ConfigureTrustOperationsModel(modelBuilder);
        ConfigureBusinessOperationsModel(modelBuilder);
        ConfigureMarketplaceModel(modelBuilder);
        ConfigureScaleModel(modelBuilder);
        ConfigureCommonRules(modelBuilder);
        ConfigureDemoModel(modelBuilder);
    }

    private static void ConfigurePlatformModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Business>().ToTable(
            "Businesses",
            "dbo",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Businesses_Rating",
                    "[AverageRating] BETWEEN 0 AND 5 AND [ReviewCount] >= 0");
                table.HasCheckConstraint(
                    "CK_Businesses_LocationSrid",
                    "[Location].STSrid = 4326");
            });
        modelBuilder.Entity<BusinessOpeningHour>().ToTable(
                "BusinessOpeningHours",
                "dbo",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_BusinessOpeningHours_DayOfWeek",
                    "[DayOfWeek] BETWEEN 0 AND 6");
                table.HasCheckConstraint(
                    "CK_BusinessOpeningHours_State",
                    "([IsClosed] = 1 AND [IsOpen24Hours] = 0 AND [OpensAt] IS NULL AND [ClosesAt] IS NULL) OR " +
                    "([IsClosed] = 0 AND [IsOpen24Hours] = 1 AND [OpensAt] IS NULL AND [ClosesAt] IS NULL) OR " +
                    "([IsClosed] = 0 AND [IsOpen24Hours] = 0 AND [OpensAt] IS NOT NULL AND [ClosesAt] IS NOT NULL AND [OpensAt] <> [ClosesAt])");
            });
        modelBuilder.Entity<AppUser>().ToTable("Users", "dbo");
        modelBuilder.Entity<Tenant>().ToTable("Tenants", "dbo");
        modelBuilder.Entity<UserRoleAssignment>().ToTable(
            "UserRoleAssignments",
            "dbo",
            table => table.HasCheckConstraint(
                "CK_UserRoleAssignments_Scope",
                "([TenantId] IS NULL AND [Role] IN (1, 4)) OR ([TenantId] IS NOT NULL AND [Role] IN (2, 3))"));
        modelBuilder.Entity<AuthSession>().ToTable("AuthSessions", "dbo");
        modelBuilder.Entity<DevicePushToken>().ToTable(
            "DevicePushTokens",
            "dbo",
            table => table.HasCheckConstraint(
                "CK_DevicePushTokens_Platform",
                "[Platform] IN (1, 2)"));

        modelBuilder.Entity<AppUser>().Property(x => x.Email).HasMaxLength(320);
        modelBuilder.Entity<AppUser>().Property(x => x.NormalizedEmail).HasMaxLength(320);
        modelBuilder.Entity<AppUser>().Property(x => x.AppointmentBookingRevision);
        modelBuilder.Entity<AppUser>().HasIndex(x => x.NormalizedEmail).IsUnique();

        modelBuilder.Entity<Tenant>().Property(x => x.Name).HasMaxLength(200);
        modelBuilder.Entity<Tenant>().Property(x => x.Slug).HasMaxLength(120);
        modelBuilder.Entity<Tenant>().HasIndex(x => x.Slug).IsUnique();

        modelBuilder.Entity<UserRoleAssignment>()
            .HasIndex(x => new { x.UserId, x.TenantId, x.Role })
            .IsUnique()
            .HasFilter("[TenantId] IS NOT NULL");
        modelBuilder.Entity<UserRoleAssignment>()
            .HasIndex(x => new { x.UserId, x.Role })
            .IsUnique()
            .HasFilter("[TenantId] IS NULL");
        modelBuilder.Entity<UserRoleAssignment>()
            .HasOne(x => x.User)
            .WithMany(x => x.RoleAssignments)
            .HasForeignKey(x => x.UserId);
        modelBuilder.Entity<UserRoleAssignment>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.RoleAssignments)
            .HasForeignKey(x => x.TenantId);

        modelBuilder.Entity<AuthSession>().Property(x => x.RefreshTokenHash).HasMaxLength(64);
        modelBuilder.Entity<AuthSession>().Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
        modelBuilder.Entity<AuthSession>().Property(x => x.RevocationReason).HasMaxLength(100);
        modelBuilder.Entity<AuthSession>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<AuthSession>().HasIndex(x => x.RefreshTokenHash).IsUnique();
        modelBuilder.Entity<AuthSession>().HasIndex(x => x.FamilyId);
        modelBuilder.Entity<AuthSession>()
            .HasOne(x => x.User)
            .WithMany(x => x.Sessions)
            .HasForeignKey(x => x.UserId);
        modelBuilder.Entity<AuthSession>()
            .HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<DevicePushToken>()
            .HasOne(x => x.User)
            .WithMany(x => x.DevicePushTokens)
            .HasForeignKey(x => x.UserId);
        modelBuilder.Entity<DevicePushToken>().Property(x => x.ExpoPushToken).HasMaxLength(200);
        modelBuilder.Entity<DevicePushToken>()
            .Property(x => x.DeviceInstallationId)
            .HasMaxLength(100);
        modelBuilder.Entity<DevicePushToken>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<DevicePushToken>().Property(x => x.LastSeenAtUtc)
            .HasConversion(new ValueConverter<DateTime, DateTime>(
                value => value,
                value => DateTime.SpecifyKind(value, DateTimeKind.Utc)));
        modelBuilder.Entity<DevicePushToken>()
            .HasIndex(x => x.ExpoPushToken)
            .IsUnique()
            .HasFilter("[IsActive] = 1");
        modelBuilder.Entity<DevicePushToken>()
            .HasIndex(x => new { x.UserId, x.DeviceInstallationId })
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        modelBuilder.Entity<Business>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Businesses)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Business>()
            .HasOne(x => x.Owner)
            .WithMany(x => x.OwnedBusinesses)
            .HasForeignKey(x => x.OwnerId);
        modelBuilder.Entity<BusinessOpeningHour>()
            .HasOne(x => x.Business)
            .WithMany(x => x.OpeningHours)
            .HasForeignKey(x => x.BusinessId);
        modelBuilder.Entity<Business>().Property(x => x.Name).HasMaxLength(200);
        modelBuilder.Entity<Business>().Property(x => x.Category).HasMaxLength(100);
        modelBuilder.Entity<Business>().Property(x => x.Location).HasColumnType("geography");
        modelBuilder.Entity<Business>().Property(x => x.City).HasMaxLength(100);
        modelBuilder.Entity<Business>().Property(x => x.District).HasMaxLength(100);
        modelBuilder.Entity<Business>().Property(x => x.Neighborhood).HasMaxLength(150);
        modelBuilder.Entity<Business>().Property(x => x.Street).HasMaxLength(200);
        modelBuilder.Entity<Business>().Property(x => x.AddressDetail).HasMaxLength(500);
        modelBuilder.Entity<Business>().Property(x => x.TimeZoneId).HasMaxLength(100);
        modelBuilder.Entity<Business>().Property(x => x.LogoUrl).HasMaxLength(2048);
        modelBuilder.Entity<Business>().HasIndex(x => x.TenantId).IsUnique();
        modelBuilder.Entity<Business>()
            .HasIndex(x => new { x.City, x.District, x.Category, x.AverageRating });
        modelBuilder.Entity<BusinessOpeningHour>()
            .HasIndex(x => new { x.BusinessId, x.DayOfWeek })
            .IsUnique();
    }

    private void ConfigureOperationalModel(ModelBuilder modelBuilder)
    {
        var utcDateTimeConverter = new ValueConverter<DateTime, DateTime>(
            value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        modelBuilder.Entity<Employee>().ToTable("Employees", "ops");
        modelBuilder.Entity<EmployeeService>().ToTable(
            "EmployeeServices",
            "ops",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_EmployeeServices_ProposalTiming",
                    "[ProposedDurationInMinutes] BETWEEN 5 AND 1440 AND [ProposedBufferInMinutes] BETWEEN 0 AND 240");
                table.HasCheckConstraint(
                    "CK_EmployeeServices_ApprovalState",
                    "([ApprovalStatus] = 1 AND [DurationInMinutes] IS NULL AND [BufferInMinutes] IS NULL AND [Price] IS NULL AND [RejectionReason] IS NULL) OR " +
                    "([ApprovalStatus] = 2 AND [DurationInMinutes] BETWEEN 5 AND 1440 AND [BufferInMinutes] BETWEEN 0 AND 240 AND [Price] >= 0 AND [RejectionReason] IS NULL) OR " +
                    "([ApprovalStatus] = 3 AND [DurationInMinutes] IS NULL AND [BufferInMinutes] IS NULL AND [Price] IS NULL AND [RejectionReason] IS NOT NULL)");
            });
        modelBuilder.Entity<Appointment>().ToTable(
            "Appointments",
            "ops",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Appointments_TimeRange",
                    "[EndAtUtc] > [StartAtUtc] AND [ReservedUntilUtc] >= [EndAtUtc]");
                table.HasCheckConstraint(
                    "CK_Appointments_Status",
                    "[Status] IN (1, 2, 3, 4, 5, 6, 7)");
                table.HasCheckConstraint(
                    "CK_Appointments_ApprovalDeadline",
                    "[ApprovalDeadlineAtUtc] >= [CreatedAt] AND [ApprovalDeadlineAtUtc] <= [StartAtUtc]");
                table.HasCheckConstraint(
                    "CK_Appointments_StatusReason",
                    "[StatusReason] = 12 OR " +
                    "([Status] = 1 AND [StatusReason] IN (1, 13)) OR " +
                    "([Status] = 2 AND [StatusReason] = 2) OR " +
                    "([Status] = 3 AND [StatusReason] = 8) OR " +
                    "([Status] = 4 AND [StatusReason] IN (3, 4, 5, 11)) OR " +
                    "([Status] = 5 AND [StatusReason] IN (9, 10)) OR " +
                    "([Status] = 6 AND [StatusReason] = 6) OR " +
                    "([Status] = 7 AND [StatusReason] = 7)");
                table.HasCheckConstraint(
                    "CK_Appointments_StatusReasonNote",
                    "([StatusReason] IN (3, 4, 5, 9) AND " +
                    "NULLIF(LTRIM(RTRIM([StatusReasonNote])), '') IS NOT NULL) OR " +
                    "[StatusReason] NOT IN (3, 4, 5, 9)");
                table.HasCheckConstraint(
                    "CK_Appointments_StatusChangedAt",
                    "[StatusChangedAtUtc] >= [CreatedAt]");
                table.HasCheckConstraint("CK_Appointments_TotalPrice", "[TotalPrice] >= 0");
            });
        modelBuilder.Entity<AppointmentStatusHistory>().ToTable(
            "AppointmentStatusHistories",
            "ops",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_AppointmentStatusHistories_Status",
                    "([FromStatus] IS NULL OR [FromStatus] IN (1, 2, 3, 4, 5, 6, 7)) " +
                    "AND [ToStatus] IN (1, 2, 3, 4, 5, 6, 7) " +
                    "AND ([FromStatus] IS NULL OR [FromStatus] <> [ToStatus])");
                table.HasCheckConstraint(
                    "CK_AppointmentStatusHistories_Actor",
                    "[ActorType] IN (1, 2, 3, 4) AND " +
                    "(([ActorType] = 1 AND [ActorUserId] IS NULL) OR " +
                    "([ActorType] <> 1 AND [ActorUserId] IS NOT NULL))");
                table.HasCheckConstraint(
                    "CK_AppointmentStatusHistories_Reason",
                    "[Reason] = 12 OR " +
                    "([FromStatus] IS NULL AND [ToStatus] = 1 AND [Reason] = 1) OR " +
                    "([FromStatus] = 2 AND [ToStatus] = 1 AND [Reason] = 13) OR " +
                    "([ToStatus] = 2 AND [Reason] = 2) OR " +
                    "([ToStatus] = 3 AND [Reason] = 8) OR " +
                    "([ToStatus] = 4 AND [Reason] IN (3, 4, 5, 11)) OR " +
                    "([ToStatus] = 5 AND [Reason] IN (9, 10)) OR " +
                    "([ToStatus] = 6 AND [Reason] = 6) OR " +
                    "([ToStatus] = 7 AND [Reason] = 7)");
                table.HasCheckConstraint(
                    "CK_AppointmentStatusHistories_ReasonNote",
                    "([Reason] IN (3, 4, 5, 9) AND " +
                    "NULLIF(LTRIM(RTRIM([ReasonNote])), '') IS NOT NULL) OR " +
                    "[Reason] NOT IN (3, 4, 5, 9)");
            });
        modelBuilder.Entity<SecurityAuditEvent>().ToTable(
            "SecurityAuditEvents",
            "ops",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_SecurityAuditEvents_EventType",
                    "[EventType] IN (1, 2)");
                table.HasCheckConstraint(
                    "CK_SecurityAuditEvents_TargetEntityType",
                    "LEN([TargetEntityType]) BETWEEN 1 AND 100");
                table.HasCheckConstraint(
                    "CK_SecurityAuditEvents_ReasonCode",
                    "LEN([ReasonCode]) BETWEEN 1 AND 100");
                table.HasCheckConstraint(
                    "CK_SecurityAuditEvents_Summary",
                    "LEN([Summary]) BETWEEN 1 AND 500");
            });
        modelBuilder.Entity<EmployeeSchedule>().ToTable(
            "EmployeeSchedules",
            "ops",
            table => table.HasCheckConstraint(
                "CK_EmployeeSchedules_TimeRange",
                "[EndsAt] > [StartsAt]"));
        modelBuilder.Entity<Review>().ToTable("Reviews", "ops");
        modelBuilder.Entity<AttendanceShift>().ToTable(
            "AttendanceShifts",
            "ops",
            table => table.HasCheckConstraint(
                "CK_AttendanceShifts_TimeRange",
                "[CheckedOutAtUtc] IS NULL OR [CheckedOutAtUtc] > [CheckedInAtUtc]"));
        modelBuilder.Entity<AttendanceScan>().ToTable(
            "AttendanceScans",
            "ops",
            table => table.HasCheckConstraint(
                "CK_AttendanceScans_Action",
                "[Action] IN (1, 2)"));
        modelBuilder.Entity<Conversation>().ToTable("Conversations", "ops");
        modelBuilder.Entity<ChatMessage>().ToTable(
            "ChatMessages",
            "ops",
            table => table.HasCheckConstraint(
                "CK_ChatMessages_Body",
                "LEN([Body]) BETWEEN 1 AND 2000"));
        modelBuilder.Entity<AppointmentReminder>().ToTable(
            "AppointmentReminders",
            "ops",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_AppointmentReminders_Status",
                    "[Status] IN (1, 2, 3, 4, 5) AND [AttemptCount] >= 0");
                table.HasCheckConstraint(
                    "CK_AppointmentReminders_DeliveryState",
                    "([Status] = 3 AND [DeliveredAtUtc] IS NOT NULL) OR " +
                    "([Status] <> 3 AND [DeliveredAtUtc] IS NULL)");
            });
        modelBuilder.Entity<EmployeeQueuePolicy>().ToTable(
            "EmployeeQueuePolicies",
            "ops",
            table => table.HasCheckConstraint(
                "CK_EmployeeQueuePolicies_Capacity",
                "([CapacityMode] = 1 AND [DailyQuota] BETWEEN 1 AND 1000 AND [MorningQuota] IS NULL AND [AfternoonQuota] IS NULL AND [AfternoonStartsAt] IS NULL) OR " +
                "([CapacityMode] = 2 AND [DailyQuota] IS NULL AND [MorningQuota] BETWEEN 1 AND 1000 AND [AfternoonQuota] BETWEEN 1 AND 1000 AND [AfternoonStartsAt] BETWEEN '10:00:00' AND '18:00:00')"));
        modelBuilder.Entity<QueueEntry>().ToTable(
            "QueueEntries",
            "ops",
            table =>
            {
                table.HasCheckConstraint("CK_QueueEntries_Number", "[QueueNumber] > 0");
                table.HasCheckConstraint("CK_QueueEntries_Period", "[Period] IN (1, 2, 3)");
                table.HasCheckConstraint("CK_QueueEntries_Status", "[Status] IN (1, 2, 3, 4, 5, 6, 7)");
                table.HasCheckConstraint(
                    "CK_QueueEntries_Cancellation",
                    "([Status] = 5 AND [CancelledAtUtc] IS NOT NULL) OR ([Status] <> 5 AND [CancelledAtUtc] IS NULL)");
                table.HasCheckConstraint(
                    "CK_QueueEntries_Lifecycle",
                    "([Status] = 1 AND [CalledAtUtc] IS NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR " +
                    "([Status] = 2 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR " +
                    "([Status] = 3 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR " +
                    "([Status] = 4 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR " +
                    "([Status] IN (5, 6) AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR " +
                    "([Status] = 7 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL)");
                table.HasCheckConstraint(
                    "CK_QueueEntries_Window",
                    "[WaitingSinceUtc] >= [JoinedAtUtc] AND ([WindowEndsAtUtc] IS NULL OR [WindowEndsAtUtc] > [JoinedAtUtc])");
                table.HasCheckConstraint(
                    "CK_QueueEntries_CallDeadline",
                    "([CalledAtUtc] IS NULL AND [CalledExpiresAtUtc] IS NULL) OR " +
                    "([CalledAtUtc] IS NOT NULL AND [CalledExpiresAtUtc] IS NOT NULL AND [CalledExpiresAtUtc] > [CalledAtUtc])");
                table.HasCheckConstraint(
                    "CK_QueueEntries_TerminalTime",
                    "(([Status] = 6 AND [ExpiredAtUtc] IS NOT NULL AND [ExpiredAtUtc] >= [JoinedAtUtc]) OR ([Status] <> 6 AND [ExpiredAtUtc] IS NULL)) AND " +
                    "(([Status] = 7 AND [NoShowAtUtc] IS NOT NULL AND [NoShowAtUtc] >= [CalledAtUtc]) OR ([Status] <> 7 AND [NoShowAtUtc] IS NULL))");
            });

        modelBuilder.Entity<Employee>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<EmployeeService>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Appointment>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<AttendanceShift>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Conversation>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<EmployeeQueuePolicy>().HasAlternateKey(x => new { x.TenantId, x.Id });

        modelBuilder.Entity<Employee>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Employees)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<EmployeeService>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.EmployeeServices)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<EmployeeSchedule>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.EmployeeSchedules)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Appointment>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Appointments)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Review>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Reviews)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<AttendanceShift>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.AttendanceShifts)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<AttendanceScan>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.AttendanceScans)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Conversation>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Conversations)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<ChatMessage>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.ChatMessages)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<AppointmentReminder>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.AppointmentReminders)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<AppointmentStatusHistory>()
            .HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SecurityAuditEvent>()
            .HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<EmployeeQueuePolicy>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.EmployeeQueuePolicies)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<QueueEntry>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.QueueEntries)
            .HasForeignKey(x => x.TenantId);

        modelBuilder.Entity<EmployeeService>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.Services)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Employee>()
            .HasOne(x => x.User)
            .WithMany(x => x.EmployeeProfiles)
            .HasForeignKey(x => x.UserId);
        modelBuilder.Entity<EmployeeSchedule>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.Schedules)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Appointment>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.Appointments)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Appointment>()
            .HasOne(x => x.EmployeeService)
            .WithMany(x => x.Appointments)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeServiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Appointment>()
            .HasOne(x => x.Customer)
            .WithMany(x => x.CustomerAppointments)
            .HasForeignKey(x => x.CustomerId);
        modelBuilder.Entity<AppointmentStatusHistory>()
            .HasOne(x => x.Appointment)
            .WithMany(x => x.Histories)
            .HasForeignKey(x => new { x.TenantId, x.AppointmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AppointmentStatusHistory>()
            .HasOne(x => x.ActorUser)
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SecurityAuditEvent>()
            .HasOne(x => x.ActorUser)
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Review>()
            .HasOne(x => x.Appointment)
            .WithMany(x => x.Reviews)
            .HasForeignKey(x => new { x.TenantId, x.AppointmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Review>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.Reviews)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Review>()
            .HasOne(x => x.Customer)
            .WithMany(x => x.CustomerReviews)
            .HasForeignKey(x => x.CustomerId);
        modelBuilder.Entity<AttendanceShift>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.AttendanceShifts)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<AttendanceScan>()
            .HasOne(x => x.AttendanceShift)
            .WithMany(x => x.Scans)
            .HasForeignKey(x => new { x.TenantId, x.AttendanceShiftId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<AttendanceScan>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.AttendanceScans)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Conversation>()
            .HasOne(x => x.Customer)
            .WithMany(x => x.CustomerConversations)
            .HasForeignKey(x => x.CustomerId);
        modelBuilder.Entity<ChatMessage>()
            .HasOne(x => x.Conversation)
            .WithMany(x => x.Messages)
            .HasForeignKey(x => new { x.TenantId, x.ConversationId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<ChatMessage>()
            .HasOne(x => x.Sender)
            .WithMany(x => x.SentChatMessages)
            .HasForeignKey(x => x.SenderId);
        modelBuilder.Entity<AppointmentReminder>()
            .HasOne(x => x.Appointment)
            .WithMany(x => x.Reminders)
            .HasForeignKey(x => new { x.TenantId, x.AppointmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<AppointmentReminder>()
            .HasOne(x => x.RecipientUser)
            .WithMany(x => x.AppointmentReminders)
            .HasForeignKey(x => x.RecipientUserId);
        modelBuilder.Entity<EmployeeQueuePolicy>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.QueuePolicies)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<EmployeeQueuePolicy>()
            .HasOne(x => x.EmployeeService)
            .WithOne(x => x.QueuePolicy)
            .HasForeignKey<EmployeeQueuePolicy>(x => new { x.TenantId, x.EmployeeServiceId })
            .HasPrincipalKey<EmployeeService>(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<QueueEntry>()
            .HasOne(x => x.EmployeeQueuePolicy)
            .WithMany(x => x.Entries)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeQueuePolicyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<QueueEntry>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.QueueEntries)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<QueueEntry>()
            .HasOne(x => x.EmployeeService)
            .WithMany(x => x.QueueEntries)
            .HasForeignKey(x => new { x.TenantId, x.EmployeeServiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<QueueEntry>()
            .HasOne(x => x.Customer)
            .WithMany(x => x.QueueEntries)
            .HasForeignKey(x => x.CustomerId);

        modelBuilder.Entity<Employee>().Property(x => x.Title).HasMaxLength(150);
        modelBuilder.Entity<Employee>().HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        modelBuilder.Entity<EmployeeService>().Property(x => x.ServiceName).HasMaxLength(200);
        modelBuilder.Entity<EmployeeService>().Property(x => x.RejectionReason).HasMaxLength(500);
        modelBuilder.Entity<EmployeeService>().Property(x => x.Price).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<EmployeeService>().HasIndex(x => new { x.TenantId, x.EmployeeId });
        modelBuilder.Entity<EmployeeSchedule>()
            .HasIndex(x => new { x.TenantId, x.EmployeeId, x.WorkDate, x.StartsAt })
            .IsUnique()
            .HasFilter("[IsActive] = 1");
        modelBuilder.Entity<Appointment>().Property(x => x.TotalPrice).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<Appointment>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<Appointment>().Property(x => x.BookingRequestId).IsRequired(false);
        modelBuilder.Entity<Appointment>().Property(x => x.CustomerNote).HasMaxLength(1000);
        modelBuilder.Entity<Appointment>().Property(x => x.StartAtUtc).HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Appointment>().Property(x => x.EndAtUtc).HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Appointment>().Property(x => x.ReservedUntilUtc).HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Appointment>().Property(x => x.ApprovalDeadlineAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Appointment>().Property(x => x.StatusChangedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Appointment>().Property(x => x.StatusReasonNote).HasMaxLength(500);
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.TenantId, x.EmployeeId, x.StartAtUtc });
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.TenantId, x.CustomerId, x.StartAtUtc });
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.CustomerId, x.StartAtUtc });
        modelBuilder.Entity<Appointment>()
            .HasIndex(x => new { x.CustomerId, x.BookingRequestId })
            .IsUnique()
            .HasFilter("[BookingRequestId] IS NOT NULL");
        modelBuilder.Entity<Appointment>()
            .HasIndex(x => new { x.Status, x.ApprovalDeadlineAtUtc })
            .HasFilter("[IsActive] = 1 AND [Status] = 1");
        modelBuilder.Entity<AppointmentStatusHistory>().Property(x => x.ReasonNote)
            .HasMaxLength(500);
        modelBuilder.Entity<AppointmentStatusHistory>().Property(x => x.ChangedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AppointmentStatusHistory>()
            .HasIndex(x => new { x.TenantId, x.AppointmentId, x.ChangedAtUtc, x.Id });
        modelBuilder.Entity<AppointmentStatusHistory>()
            .HasIndex(x => new { x.ActorUserId, x.ChangedAtUtc });
        modelBuilder.Entity<SecurityAuditEvent>().Property(x => x.TargetEntityType)
            .HasMaxLength(SecurityAuditEvent.TargetEntityTypeMaxLength);
        modelBuilder.Entity<SecurityAuditEvent>().Property(x => x.ReasonCode)
            .HasMaxLength(SecurityAuditEvent.ReasonCodeMaxLength);
        modelBuilder.Entity<SecurityAuditEvent>().Property(x => x.Summary)
            .HasMaxLength(SecurityAuditEvent.SummaryMaxLength);
        modelBuilder.Entity<SecurityAuditEvent>().Property(x => x.OccurredAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<SecurityAuditEvent>()
            .HasIndex(x => new { x.TenantId, x.EventType, x.OccurredAtUtc });
        modelBuilder.Entity<SecurityAuditEvent>()
            .HasIndex(x => new
            {
                x.TenantId,
                x.TargetEntityType,
                x.TargetEntityId,
                x.OccurredAtUtc
            });
        modelBuilder.Entity<Review>().HasIndex(x => new { x.TenantId, x.AppointmentId }).IsUnique();
        modelBuilder.Entity<AttendanceShift>()
            .Property(x => x.CheckedInAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AttendanceShift>()
            .Property(x => x.CheckedOutAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AttendanceScan>()
            .Property(x => x.ScannedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AttendanceShift>()
            .HasIndex(x => new { x.TenantId, x.EmployeeId })
            .IsUnique()
            .HasFilter("[CheckedOutAtUtc] IS NULL AND [IsActive] = 1");
        modelBuilder.Entity<AttendanceShift>()
            .HasIndex(x => new { x.TenantId, x.EmployeeId, x.CheckedInAtUtc });
        modelBuilder.Entity<AttendanceScan>()
            .HasIndex(x => new { x.TenantId, x.EmployeeId, x.TokenId })
            .IsUnique();
        modelBuilder.Entity<Conversation>()
            .Property(x => x.LastMessageAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<Conversation>()
            .HasIndex(x => new { x.TenantId, x.CustomerId })
            .IsUnique();
        modelBuilder.Entity<Conversation>()
            .HasIndex(x => new { x.TenantId, x.LastMessageAtUtc });
        modelBuilder.Entity<ChatMessage>().Property(x => x.Body).HasMaxLength(2000);
        modelBuilder.Entity<ChatMessage>()
            .Property(x => x.SentAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<ChatMessage>()
            .HasIndex(x => new { x.TenantId, x.ConversationId, x.SentAtUtc });
        modelBuilder.Entity<ChatMessage>()
            .HasIndex(x => new { x.TenantId, x.ConversationId, x.ClientMessageId })
            .IsUnique();
        modelBuilder.Entity<AppointmentReminder>().Property(x => x.BackgroundJobId).HasMaxLength(100);
        modelBuilder.Entity<AppointmentReminder>().Property(x => x.LastError).HasMaxLength(1000);
        modelBuilder.Entity<AppointmentReminder>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<AppointmentReminder>()
            .Property(x => x.DueAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AppointmentReminder>()
            .Property(x => x.LastAttemptAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AppointmentReminder>()
            .Property(x => x.DeliveredAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<AppointmentReminder>()
            .HasIndex(x => new { x.TenantId, x.AppointmentId, x.Type, x.ScheduleRevision })
            .IsUnique();
        modelBuilder.Entity<AppointmentReminder>()
            .HasIndex(x => new { x.Status, x.BackgroundJobId, x.DueAtUtc });
        modelBuilder.Entity<AppointmentReminder>()
            .HasIndex(x => new { x.RecipientUserId, x.DeliveredAtUtc });
        modelBuilder.Entity<EmployeeQueuePolicy>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<EmployeeQueuePolicy>()
            .HasIndex(x => new { x.TenantId, x.EmployeeServiceId })
            .IsUnique();
        modelBuilder.Entity<QueueEntry>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<QueueEntry>()
            .Property(x => x.JoinedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>()
            .Property(x => x.CancelledAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>()
            .Property(x => x.CalledAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>()
            .Property(x => x.ServiceStartedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>()
            .Property(x => x.CompletedAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>().Property(x => x.WaitingSinceUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>().Property(x => x.WindowEndsAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>().Property(x => x.CalledExpiresAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>().Property(x => x.ExpiredAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>().Property(x => x.NoShowAtUtc)
            .HasConversion(utcDateTimeConverter);
        modelBuilder.Entity<QueueEntry>()
            .HasIndex(x => new { x.TenantId, x.EmployeeId })
            .IsUnique()
            .HasFilter("[IsActive] = 1 AND [Status] IN (2, 3)");
        modelBuilder.Entity<QueueEntry>()
            .HasIndex(x => new { x.Status, x.WindowEndsAtUtc, x.CalledExpiresAtUtc });
        modelBuilder.Entity<QueueEntry>()
            .HasIndex(x => new { x.TenantId, x.EmployeeServiceId, x.QueueDate, x.QueueNumber })
            .IsUnique();
        modelBuilder.Entity<QueueEntry>()
            .HasIndex(x => new
            {
                x.TenantId,
                x.EmployeeServiceId,
                x.QueueDate,
                x.CustomerId
            })
            .IsUnique()
            .HasFilter("[Status] IN (1, 2, 3) AND [IsActive] = 1");
        modelBuilder.Entity<QueueEntry>()
            .HasIndex(x => new { x.TenantId, x.EmployeeServiceId, x.QueueDate, x.Period, x.Status });

        modelBuilder.Entity<Employee>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<EmployeeService>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<EmployeeSchedule>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<Appointment>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<AppointmentStatusHistory>().HasQueryFilter(
            x => TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<SecurityAuditEvent>().HasQueryFilter(
            x => TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<Review>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<AttendanceShift>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<AttendanceScan>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<Conversation>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<ChatMessage>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<AppointmentReminder>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<EmployeeQueuePolicy>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        modelBuilder.Entity<QueueEntry>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
    }

    private static void ConfigureCommonRules(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.FindProperty("Id") is null) continue;
            modelBuilder.Entity(entityType.ClrType)
                .Property("Id")
                .HasDefaultValueSql("NEWSEQUENTIALID()");
        }

        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes()
                     .SelectMany(entity => entity.GetForeignKeys())
                     .Where(foreignKey => !foreignKey.IsOwnership))
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }

        modelBuilder.Entity<Business>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<BusinessOpeningHour>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<AppUser>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Tenant>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<UserRoleAssignment>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<DevicePushToken>().HasQueryFilter(x => x.IsActive);
    }
}
