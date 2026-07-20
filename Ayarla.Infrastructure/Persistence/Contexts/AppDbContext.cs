using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Context;

public class AppDbContext : DbContext
{
    private readonly ITenantService _tenantService;
    public string? TenantSchema {get;}
    
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantService tenantService)
    {
        _tenantService = tenantService;
        TenantSchema = _tenantService.GetTenantSchema();
    }
    //Shared Tables
    public DbSet<Customer> Customers{get; set;} = null!;
    public DbSet<Business> Businesses{get; set;} = null!;
    //Tenant Tables
    public DbSet<Employee> Employees { get; set; } = null!;
    public DbSet<EmployeeService> EmployeeServices { get; set; } = null!;
    public DbSet<Appointment> Appointments { get; set; } = null!;
    public DbSet<EmployeeService> EmployeeShiftLogs { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        string schema = !string.IsNullOrWhiteSpace(TenantSchema) ? TenantSchema : "dbo";

        modelBuilder.Entity<Customer>().ToTable("Customers", "dbo");
        modelBuilder.Entity<Business>().ToTable("Businesses", "dbo");
        //
        modelBuilder.Entity<Employee>().ToTable("Employees", schema);
        modelBuilder.Entity<EmployeeService>().ToTable("EmployeeServices", schema);
        modelBuilder.Entity<Appointment>().ToTable("Appoinments", schema);
        modelBuilder.Entity<EmployeeShiftLog>().ToTable("EmployeeShiftLog", schema);

        //Global Rules
        foreach(var entityType in modelBuilder.Model.GetEntityTypes())
        {
            modelBuilder.Entity(entityType.ClrType)
            .Property("Id")
            .HasDefaultValueSql("NEWSEQUENTIALID()");
        }
        modelBuilder.Entity<Customer>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Business>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Employee>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeService>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<Appointment>().HasQueryFilter(x => x.IsActive);
        modelBuilder.Entity<EmployeeShiftLog>().HasQueryFilter(x => x.IsActive);

    }


}