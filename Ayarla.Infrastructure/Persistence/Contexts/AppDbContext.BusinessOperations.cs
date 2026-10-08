using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    public DbSet<WeeklyScheduleTemplate> WeeklyScheduleTemplates => Set<WeeklyScheduleTemplate>();
    public DbSet<WeeklyScheduleDay> WeeklyScheduleDays => Set<WeeklyScheduleDay>();
    public DbSet<AvailabilityException> AvailabilityExceptions => Set<AvailabilityException>();
    public DbSet<AppointmentMove> AppointmentMoves => Set<AppointmentMove>();

    private void ConfigureBusinessOperationsModel(ModelBuilder model)
    {
        model.Entity<Employee>().Property(x => x.OperationPermissions).HasDefaultValue(Ayarla.Domain.Enums.BusinessPermission.None);
        model.Entity<Employee>().ToTable("Employees", "ops", t =>
            t.HasCheckConstraint("CK_Employees_OperationPermissions", "[OperationPermissions] BETWEEN 0 AND 15"));
        var template = model.Entity<WeeklyScheduleTemplate>();
        template.ToTable("WeeklyScheduleTemplates", "ops");
        template.Property(x => x.Name).HasMaxLength(100);
        template.HasAlternateKey(x => new { x.TenantId, x.Id });
        template.HasOne<Employee>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        template.HasMany(x => x.Days).WithOne().HasForeignKey(x => new { x.TenantId, x.TemplateId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        template.HasIndex(x => new { x.TenantId, x.EmployeeId });
        template.HasQueryFilter(x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        var day = model.Entity<WeeklyScheduleDay>();
        day.ToTable("WeeklyScheduleDays", "ops", t => t.HasCheckConstraint("CK_WeeklyScheduleDays_Window",
            "[DayOfWeek] BETWEEN 0 AND 6 AND [StartsAt] < [EndsAt]"));
        day.HasQueryFilter(x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        var exception = model.Entity<AvailabilityException>();
        exception.ToTable("AvailabilityExceptions", "ops", t =>
        {
            t.HasCheckConstraint("CK_AvailabilityExceptions_Window", "[StartsAtUtc] < [EndsAtUtc]");
            t.HasCheckConstraint("CK_AvailabilityExceptions_Scope", "([Kind] IN (1,2) AND [EmployeeId] IS NOT NULL) OR ([Kind] = 3 AND [EmployeeId] IS NULL)");
        });
        exception.Property(x => x.Reason).HasMaxLength(500);
        exception.HasOne<Employee>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        exception.HasOne<Ayarla.Domain.Entities.Shared.Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        exception.HasIndex(x => new { x.TenantId, x.StartsAtUtc, x.EndsAtUtc });
        var utc = new ValueConverter<DateTime, DateTime>(x => x, x => DateTime.SpecifyKind(x, DateTimeKind.Utc));
        exception.Property(x => x.StartsAtUtc).HasConversion(utc);
        exception.Property(x => x.EndsAtUtc).HasConversion(utc);
        exception.HasQueryFilter(x => x.IsActive && TenantId.HasValue && x.TenantId == TenantId);
        var move = model.Entity<AppointmentMove>();
        move.ToTable("AppointmentMoves", "ops");
        move.Property(x => x.Reason).HasMaxLength(500);
        move.Property(x => x.PreviousStartAtUtc).HasConversion(utc);
        move.Property(x => x.NewStartAtUtc).HasConversion(utc);
        move.HasIndex(x => new { x.TenantId, x.AppointmentId, x.RequestId }).IsUnique();
        move.HasOne<Appointment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AppointmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        move.HasOne<Ayarla.Domain.Entities.Shared.AppUser>().WithMany().HasForeignKey(x => x.ActorUserId);
        move.HasQueryFilter(x => TenantId.HasValue && x.TenantId == TenantId);
        model.Entity<AppointmentReminder>().Property(x => x.AppointmentStartAtUtc).HasConversion(utc);
    }
}
