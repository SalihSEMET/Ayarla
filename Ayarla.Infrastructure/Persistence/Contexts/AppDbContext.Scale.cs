using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public sealed class DiscoveryOpenState { public bool IsOpen { get; set; } }

public partial class AppDbContext
{
    public IQueryable<DiscoveryOpenState> DiscoveryOpenAt(Guid businessId, DateTime atUtc,
        DateOnly localDate, string windowsTimeZone) => FromExpression(() => DiscoveryOpenAt(businessId, atUtc, localDate, windowsTimeZone));

    private void ConfigureScaleModel(ModelBuilder model)
    {
        model.Entity<DiscoveryOpenState>().HasNoKey().ToFunction("DiscoveryOpenAt");
        model.HasDbFunction(typeof(AppDbContext).GetMethod(nameof(DiscoveryOpenAt))!)
            .HasName("DiscoveryOpenAt").HasSchema("ops");
        model.Entity<Appointment>().HasIndex(x => new { x.TenantId, x.StartAtUtc, x.Id })
            .HasFilter("[IsActive] = 1");
        model.Entity<Review>().HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id })
            .HasFilter("[IsActive] = 1 AND [IsModerationHidden] = 0");
        model.Entity<Business>().HasIndex(x => new { x.CreatedAt, x.Id }).HasFilter("[IsActive] = 1");
        model.Entity<Business>().HasIndex(x => new { x.TimeZoneId, x.Id }).HasFilter("[IsActive] = 1");
        model.Entity<Business>().Property<string>("SearchCity").HasMaxLength(100)
            .UseCollation("Turkish_100_CI_AI").HasComputedColumnSql("[City]", stored: true);
        model.Entity<Business>().Property<string>("SearchDistrict").HasMaxLength(100)
            .UseCollation("Turkish_100_CI_AI").HasComputedColumnSql("[District]", stored: true);
        model.Entity<Business>().HasIndex("SearchCity", "SearchDistrict", "CategoryId", "AverageRating", "Id")
            .HasFilter("[IsActive] = 1");
        model.Entity<Conversation>().HasIndex(x => new { x.TenantId, x.LastMessageAtUtc, x.Id }).HasFilter("[IsActive] = 1");
        model.Entity<Conversation>().HasIndex(x => new { x.CustomerId, x.LastMessageAtUtc, x.Id }).HasFilter("[IsActive] = 1");
        model.Entity<ChatMessage>().HasIndex(x => new { x.TenantId, x.ConversationId, x.SentAtUtc, x.Id })
            .HasFilter("[IsActive] = 1 AND [IsModerationHidden] = 0");
        model.Entity<AvailabilityException>().HasIndex(x => new { x.TenantId, x.StartsAtUtc, x.EndsAtUtc }, "IX_AvailabilityExceptions_BusinessClosures")
            .HasFilter("[IsActive] = 1 AND [Kind] = 3");
        // Report decisions remain readable when archived; their existing list
        // semantics include inactive rows. A filtered index cannot serve that list.
        model.Entity<ModerationReport>().HasIndex(x => new { x.CreatedAt, x.Id });
        model.Entity<ModerationReport>().HasIndex(x => new { x.ReporterId, x.CreatedAt, x.Id });
        model.Entity<ModerationReport>().HasIndex(x => new { x.TargetKind, x.TargetId, x.CreatedAt, x.Id });
    }
}
