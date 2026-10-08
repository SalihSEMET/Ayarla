using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    public DbSet<CustomerBusinessBookmark> CustomerBusinessBookmarks => Set<CustomerBusinessBookmark>();
    public DbSet<CustomerSavedSearch> CustomerSavedSearches => Set<CustomerSavedSearch>();
    public DbSet<SlotWaitlistEntry> SlotWaitlistEntries => Set<SlotWaitlistEntry>();
    public DbSet<MarketplaceMedia> MarketplaceMedia => Set<MarketplaceMedia>();
    private static void ConfigureMarketplaceModel(ModelBuilder model)
    {
        var business = model.Entity<Business>();
        business.Property(x => x.CategoryId).HasMaxLength(40).HasDefaultValue("other");
        business.ToTable("Businesses", "dbo", t => t.HasCheckConstraint("CK_Business_CategoryId", "[CategoryId] IN ('hair','barber','beauty','spa','fitness','pet','education','other')"));
        business.Property(x => x.Description).HasMaxLength(3000).HasDefaultValue("");
        business.Property(x => x.Phone).HasMaxLength(30);
        business.Property(x => x.WebsiteUrl).HasMaxLength(500);
        business.Property(x => x.InstagramUrl).HasMaxLength(500);
        business.Property(x => x.Amenities).HasMaxLength(200).HasDefaultValue("");
        business.HasIndex(x => new { x.CategoryId, x.City, x.District, x.AverageRating });
        model.Entity<Employee>().Property(x => x.Biography).HasMaxLength(1500).HasDefaultValue("");
        model.Entity<EmployeeService>().Property(x => x.Description).HasMaxLength(1500).HasDefaultValue("");
        var bookmark = model.Entity<CustomerBusinessBookmark>();
        bookmark.ToTable("CustomerBusinessBookmarks", "dbo");
        bookmark.HasIndex(x => new { x.UserId, x.BusinessId }).IsUnique();
        bookmark.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        bookmark.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId);
        var search = model.Entity<CustomerSavedSearch>();
        search.ToTable("CustomerSavedSearches", "dbo");
        search.Property(x => x.Name).HasMaxLength(80);
        search.Property(x => x.FiltersJson).HasMaxLength(2000);
        search.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        search.HasIndex(x => new { x.UserId, x.Name }).IsUnique();
        var wait = model.Entity<SlotWaitlistEntry>();
        wait.ToTable("SlotWaitlistEntries", "dbo", t => t.HasCheckConstraint("CK_SlotWaitlist_Status", "[Status] BETWEEN 1 AND 4"));
        wait.Property(x => x.RowVersion).IsRowVersion();
        wait.HasIndex(x => new { x.CustomerId, x.ServiceId, x.Date }).IsUnique().HasFilter("[Status] = 1");
        wait.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
        wait.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CustomerId);
        wait.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId);
        wait.HasOne<EmployeeService>().WithMany().HasForeignKey(x => new { x.TenantId, x.ServiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        wait.HasOne<Employee>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        var media = model.Entity<MarketplaceMedia>();
        media.ToTable("MarketplaceMedia", "dbo", t => {
            t.HasCheckConstraint("CK_MarketplaceMedia_Kind", "([Kind] IN ('logo','cover','gallery') AND [EmployeeId] IS NULL) OR ([Kind] = 'employee' AND [EmployeeId] IS NOT NULL)");
            t.HasCheckConstraint("CK_MarketplaceMedia_Size", "DATALENGTH([Content]) BETWEEN 1 AND 2097152");
        });
        media.Property(x => x.Kind).HasMaxLength(20);
        media.Property(x => x.ContentType).HasMaxLength(40);
        media.Property(x => x.Content).HasMaxLength(2097152);
        media.HasIndex(x => new { x.TenantId, x.Kind, x.EmployeeId });
        media.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId);
        media.HasOne<Employee>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        var utc = new ValueConverter<DateTime, DateTime>(x => x, x => DateTime.SpecifyKind(x, DateTimeKind.Utc));
        bookmark.Property(x => x.ViewedAtUtc).HasConversion(utc);
        wait.Property(x => x.ExpiresAtUtc).HasConversion(utc);
        wait.Property(x => x.NotifiedAtUtc).HasConversion(utc);
    }
}
