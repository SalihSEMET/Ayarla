using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public class AppDbContext : DbContext
{
    private readonly ITenantService _tenantService;
    public string? TenantSchema { get; }
    
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService) : base(options)
    {
        _tenantService = tenantService;
        TenantSchema = _tenantService.GetTenantSchema();
    }

    // Shared Tables
    public DbSet<AppUser> Users {get; set;} = null!;
    public DbSet<Customer> Customers { get; set; } = null!;
    public DbSet<Business> Businesses { get; set; } = null!;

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

        modelBuilder.Entity<Customer>().ToTable("Customers", "dbo");
        modelBuilder.Entity<Business>().ToTable("Businesses", "dbo");
        modelBuilder.Entity<AppUser>().ToTable("Users","dbo");
        modelBuilder.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();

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

        modelBuilder.Entity<Customer>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Business>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Employee>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeService>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Appointment>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeShiftLog>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<AppUser>().HasQueryFilter(x => x.IsActive);
    }
}