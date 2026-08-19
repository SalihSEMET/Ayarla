using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService)
        : base(options)
    {
        TenantId = tenantService.GetTenantId();
    }

    public Guid? TenantId { get; }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserRoleAssignment> UserRoleAssignments => Set<UserRoleAssignment>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeService> EmployeeServices => Set<EmployeeService>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<EmployeeShiftLog> EmployeeShiftLogs => Set<EmployeeShiftLog>();
    public DbSet<Review> Reviews => Set<Review>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("dbo");
        ConfigurePlatformModel(modelBuilder);
        ConfigureOperationalModel(modelBuilder);
        ConfigureCommonRules(modelBuilder);
    }

    private static void ConfigurePlatformModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Business>().ToTable("Businesses", "dbo");
        modelBuilder.Entity<AppUser>().ToTable("Users", "dbo");
        modelBuilder.Entity<Tenant>().ToTable("Tenants", "dbo");
        modelBuilder.Entity<UserRoleAssignment>().ToTable(
            "UserRoleAssignments",
            "dbo",
            table => table.HasCheckConstraint(
                "CK_UserRoleAssignments_Scope",
                "([TenantId] IS NULL AND [Role] IN (1, 4)) OR ([TenantId] IS NOT NULL AND [Role] IN (2, 3))"));
        modelBuilder.Entity<AuthSession>().ToTable("AuthSessions", "dbo");

        modelBuilder.Entity<AppUser>().Property(x => x.Email).HasMaxLength(320);
        modelBuilder.Entity<AppUser>().Property(x => x.NormalizedEmail).HasMaxLength(320);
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

        modelBuilder.Entity<Business>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Businesses)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Business>()
            .HasOne(x => x.Owner)
            .WithMany(x => x.OwnedBusinesses)
            .HasForeignKey(x => x.OwnerId);
    }

    private void ConfigureOperationalModel(ModelBuilder modelBuilder)
    {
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
        modelBuilder.Entity<Appointment>().ToTable("Appointments", "ops");
        modelBuilder.Entity<EmployeeShiftLog>().ToTable("EmployeeShiftLogs", "ops");
        modelBuilder.Entity<Review>().ToTable("Reviews", "ops");

        modelBuilder.Entity<Employee>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<EmployeeService>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<Appointment>().HasAlternateKey(x => new { x.TenantId, x.Id });

        modelBuilder.Entity<Employee>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Employees)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<EmployeeService>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.EmployeeServices)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<EmployeeShiftLog>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.EmployeeShiftLogs)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Appointment>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Appointments)
            .HasForeignKey(x => x.TenantId);
        modelBuilder.Entity<Review>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Reviews)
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
        modelBuilder.Entity<EmployeeShiftLog>()
            .HasOne(x => x.Employee)
            .WithMany(x => x.ShiftLogs)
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

        modelBuilder.Entity<Employee>().Property(x => x.Title).HasMaxLength(150);
        modelBuilder.Entity<Employee>().HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        modelBuilder.Entity<EmployeeService>().Property(x => x.ServiceName).HasMaxLength(200);
        modelBuilder.Entity<EmployeeService>().Property(x => x.RejectionReason).HasMaxLength(500);
        modelBuilder.Entity<EmployeeService>().Property(x => x.Price).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<EmployeeService>().HasIndex(x => new { x.TenantId, x.EmployeeId });
        modelBuilder.Entity<EmployeeShiftLog>().HasIndex(x => new { x.TenantId, x.EmployeeId, x.ShiftDate });
        modelBuilder.Entity<Appointment>().Property(x => x.TotalPrice).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.TenantId, x.EmployeeId, x.StartTime });
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.TenantId, x.CustomerId, x.StartTime });
        modelBuilder.Entity<Review>().HasIndex(x => new { x.TenantId, x.AppointmentId }).IsUnique();

        modelBuilder.Entity<Employee>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId.Value);
        modelBuilder.Entity<EmployeeService>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId.Value);
        modelBuilder.Entity<EmployeeShiftLog>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId.Value);
        modelBuilder.Entity<Appointment>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId.Value);
        modelBuilder.Entity<Review>().HasQueryFilter(
            x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId.Value);
    }

    private static void ConfigureCommonRules(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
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
        modelBuilder.Entity<AppUser>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Tenant>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<UserRoleAssignment>().HasQueryFilter(x => x.IsActive);
    }
}
