using System.Data;
using System.Text.Json;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.DemoSeeder;

internal static class DemoMediaRefresh
{
    public static async Task RunAsync(AppDbContext db, string workspace)
    {
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Media refresh does not apply migrations. Bring the database schema up to date separately.");
        var assets = Path.Combine(workspace, "tools", "Ayarla.DemoSeeder", "assets");
        var photos = DemoCatalog.Businesses.ToDictionary(x => x.Slug, x => DemoMediaAssets.ReadPortraits(assets, x));
        var logos = DemoCatalog.Businesses.ToDictionary(x => x.Slug, DemoMediaAssets.DrawLogo);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var before = await CountsAsync(db);
        var replaced = 0; var unchanged = 0;

        void Replace(Business business, MarketplaceMedia current, byte[] content, string contentType, byte[] legacy)
        {
            if (current.ContentType == contentType && current.Content.AsSpan().SequenceEqual(content))
            {
                unchanged++; return;
            }
            // Refuse to overwrite a manually uploaded demo photo/logo as well as non-demo records.
            if (current.ContentType != "image/png" || !DemoMediaAssets.MatchesLegacyBadge(current.Content, legacy))
                throw new InvalidOperationException($"Media {current.Id} was customized. No media refresh will be committed.");
            var replacement = new MarketplaceMedia { BusinessId = business.Id, TenantId = business.TenantId,
                EmployeeId = current.EmployeeId, Kind = current.Kind, Content = content, ContentType = contentType };
            db.MarketplaceMedia.Remove(current); db.MarketplaceMedia.Add(replacement);
            if (current.Kind == "logo") business.LogoUrl = "/api/marketplace/media/" + replacement.Id;
            replaced++;
        }

        foreach (var spec in DemoCatalog.Businesses)
        {
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(x => x.Slug == "demo-" + spec.Slug && x.IsActive);
            var business = await db.Businesses.IgnoreQueryFilters().SingleAsync(x => x.TenantId == tenant.Id && x.IsActive);
            var owner = await db.Users.IgnoreQueryFilters().SingleAsync(x => x.Id == business.OwnerId);
            if (business.Name != spec.Name || business.VerificationEvidence !=
                "LocalDemoSeeder:v1; synthetic business, people, address and AI-generated photos." ||
                owner.NormalizedEmail != (spec.Slug + ".owner@ayarla.test").ToUpperInvariant())
                throw new InvalidOperationException("Expected local demo identity/evidence not found. Nothing will be committed.");
            var media = await db.MarketplaceMedia.Where(x => x.TenantId == tenant.Id && x.BusinessId == business.Id && x.IsActive).ToListAsync();
            var logo = media.Single(x => x.Kind == "logo" && x.EmployeeId == null);
            if (business.LogoUrl != "/api/marketplace/media/" + logo.Id)
                throw new InvalidOperationException("Demo logo reference was customized. Nothing will be committed.");
            Replace(business, logo, logos[spec.Slug], "image/png", DemoMediaAssets.DrawLegacyBadge(spec.Initials, spec.Color));
            for (var index = 0; index < spec.Staff.Length; index++)
            {
                var staff = spec.Staff[index];
                var email = $"{spec.Slug}.staff{index + 1}@ayarla.test".ToUpperInvariant();
                var user = await db.Users.IgnoreQueryFilters().SingleAsync(x => x.NormalizedEmail == email && x.IsActive);
                var employee = await db.Employees.IgnoreQueryFilters().SingleAsync(x => x.TenantId == tenant.Id && x.UserId == user.Id && x.IsActive);
                if (user.FirstName != staff.First || user.LastName != staff.Last)
                    throw new InvalidOperationException("Demo employee identity was customized. Nothing will be committed.");
                var portrait = media.Single(x => x.Kind == "employee" && x.EmployeeId == employee.Id);
                Replace(business, portrait, photos[spec.Slug][index], "image/jpeg",
                    DemoMediaAssets.DrawLegacyBadge(staff.First[..1] + staff.Last[..1], spec.Color));
            }
            Console.WriteLine($"Prepared demo media refresh: {spec.Name}.");
        }
        await db.SaveChangesAsync();
        var after = await CountsAsync(db);
        if (!before.SequenceEqual(after)) throw new InvalidOperationException("Record counts changed unexpectedly; transaction will roll back.");
        await tx.CommitAsync();
        Console.WriteLine(JsonSerializer.Serialize(new { replaced, unchanged, businesses = 8, employeePortraits = 32, countsPreserved = true }));
        Console.WriteLine("Demo media refresh committed. Accounts, credentials, schedules, bookings, cover/gallery images and non-demo media were preserved. No email/push was sent and no server was started.");
    }

    private static async Task<int[]> CountsAsync(AppDbContext db) =>
    [await db.Users.IgnoreQueryFilters().CountAsync(), await db.Tenants.IgnoreQueryFilters().CountAsync(),
     await db.Businesses.IgnoreQueryFilters().CountAsync(), await db.Employees.IgnoreQueryFilters().CountAsync(),
     await db.EmployeeServices.IgnoreQueryFilters().CountAsync(), await db.EmployeeSchedules.IgnoreQueryFilters().CountAsync(),
     await db.Appointments.IgnoreQueryFilters().CountAsync(), await db.Reviews.IgnoreQueryFilters().CountAsync(),
     await db.MarketplaceMedia.CountAsync(), await db.BusinessOpeningHours.CountAsync()];
}
