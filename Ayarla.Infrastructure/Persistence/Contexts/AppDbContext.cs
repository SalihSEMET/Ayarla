using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public class AppDbContext : DbContext
{
    private readonly ITenantService _tenantService;
    public Guid? TenantId { get; }
    public string? TenantSchema { get; }
    
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService) : base(options)
    {
        _tenantService = tenantService;
        TenantId = _tenantService.GetTenantId();
        TenantSchema = TenantId.HasValue ? TenantSchemaName.FromTenantId(TenantId.Value) : null;
    }

    // Shared Tables
    public DbSet<AppUser> Users {get; set;} = null!;
    public DbSet<Business> Businesses { get; set; } = null!;
    public DbSet<Tenant> Tenants { get; set; } = null!;
    public DbSet<UserRoleAssignment> UserRoleAssignments { get; set; } = null!;
    public DbSet<AuthSession> AuthSessions { get; set; } = null!;

    // Tenant Tables
    public DbSet<Employee> Employees { get; set; } = null!;
    public DbSet<EmployeeService> EmployeeServices { get; set; } = null!;
    public DbSet<Appointment> Appointments { get; set; } = null!;
    
    public DbSet<EmployeeShiftLog> EmployeeShiftLogs { get; set; } = null!;

    public DbSet<Review> Reviews{get; set;}


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        string schema = !string.IsNullOrWhiteSpace(TenantSchema) ? TenantSchema : "dbo";

        modelBuilder.HasDefaultSchema(schema);

        modelBuilder.Entity<Business>().ToTable("Businesses", "dbo");
        modelBuilder.Entity<AppUser>().ToTable("Users","dbo");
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
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<UserRoleAssignment>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.RoleAssignments)
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AuthSession>().Property(x => x.RefreshTokenHash).HasMaxLength(64);
        modelBuilder.Entity<AuthSession>().Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
        modelBuilder.Entity<AuthSession>().Property(x => x.RevocationReason).HasMaxLength(100);
        modelBuilder.Entity<AuthSession>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<AuthSession>().HasIndex(x => x.RefreshTokenHash).IsUnique();
        modelBuilder.Entity<AuthSession>().HasIndex(x => x.FamilyId);
        modelBuilder.Entity<AuthSession>()
            .HasOne(x => x.User)
            .WithMany(x => x.Sessions)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AuthSession>()
            .HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Business>()
            .HasOne(x => x.Tenant)
            .WithMany(x => x.Businesses)
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Business>()
            .HasOne(x => x.Owner)
            .WithMany(x => x.OwnedBusinesses)
            .HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Employee>().ToTable("Employees");
        modelBuilder.Entity<EmployeeService>().ToTable("EmployeeServices");
        modelBuilder.Entity<Appointment>().ToTable("Appointments");
        modelBuilder.Entity<EmployeeShiftLog>().ToTable("EmployeeShiftLogs");
        modelBuilder.Entity<EmployeeService>()
            .Property(e => e.Price)
            .HasColumnType("decimal(18,2)"); 

        modelBuilder.Entity<Appointment>()
            .Property(e => e.TotalPrice)
            .HasColumnType("decimal(18,2)");
        // Global Rules
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            modelBuilder.Entity(entityType.ClrType)
                .Property("Id")
                .HasDefaultValueSql("NEWSEQUENTIALID()");
        }
        
        var cascadeFKs = modelBuilder.Model.GetEntityTypes()
            .SelectMany(t => t.GetForeignKeys())
            .Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade);

        foreach (var fk in cascadeFKs)
        {
            fk.DeleteBehavior = DeleteBehavior.Restrict;
        }

        modelBuilder.Entity<Business>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Employee>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeService>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Appointment>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeShiftLog>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<AppUser>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Tenant>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<UserRoleAssignment>().HasQueryFilter(x => x.IsActive);
    }
}
