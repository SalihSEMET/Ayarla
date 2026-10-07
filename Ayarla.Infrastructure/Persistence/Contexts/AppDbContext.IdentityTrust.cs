using Ayarla.Domain.Entities.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    public DbSet<AccountSecurityToken> AccountSecurityTokens => Set<AccountSecurityToken>();
    public DbSet<RevokedSessionFamily> RevokedSessionFamilies => Set<RevokedSessionFamily>();
    public DbSet<AccountEmailOutbox> AccountEmailOutbox => Set<AccountEmailOutbox>();
    public DbSet<AccountEmailDeliveryState> AccountEmailDeliveryStates => Set<AccountEmailDeliveryState>();
    public DbSet<AccountEmailDeliveryAttempt> AccountEmailDeliveryAttempts => Set<AccountEmailDeliveryAttempt>();
    public DbSet<TrustAuditEvent> TrustAuditEvents => Set<TrustAuditEvent>();

    private static void ConfigureIdentityTrustModel(ModelBuilder model)
    {
        model.Entity<AppUser>().Property(x => x.SecurityRowVersion).IsRowVersion();
        model.Entity<AppUser>().Property(x => x.ProtectedMfaSecret).HasMaxLength(2000);
        model.Entity<AppUser>().Property(x => x.ProtectedPendingMfaSecret).HasMaxLength(2000);
        var token = model.Entity<AccountSecurityToken>();
        token.ToTable("AccountSecurityTokens", "dbo");
        token.Property(x => x.Purpose).HasMaxLength(30);
        token.Property(x => x.TokenHash).HasMaxLength(64);
        token.Property(x => x.ProtectedChallengeKey).HasMaxLength(2000);
        token.Property(x => x.RowVersion).IsRowVersion();
        token.HasIndex(x => x.TokenHash).IsUnique();
        token.HasIndex(x => new { x.UserId, x.Purpose, x.CreatedAt });
        var family = model.Entity<RevokedSessionFamily>();
        family.ToTable("RevokedSessionFamilies", "dbo");
        family.HasIndex(x => x.FamilyId).IsUnique();
        var email = model.Entity<AccountEmailOutbox>();
        email.ToTable("AccountEmailOutbox", "dbo");
        email.Property(x => x.ProtectedPayload).HasMaxLength(16000);
        email.Property(x => x.Template).HasMaxLength(40);
        email.Property(x => x.LastErrorCode).HasMaxLength(80);
        email.Property(x => x.RowVersion).IsRowVersion();
        email.HasIndex(x => new { x.DeliveredAtUtc, x.PermanentlyFailed, x.NextAttemptAtUtc });
        var delivery = model.Entity<AccountEmailDeliveryState>();
        delivery.ToTable("AccountEmailDeliveryStates", "dbo");
        delivery.Property(x => x.LastErrorCode).HasMaxLength(80);
        delivery.Property(x => x.RowVersion).IsRowVersion();
        delivery.HasData(new
        {
            Id = AccountEmailDeliveryState.SingletonId,
            CreatedAt = new DateTime(2026, 10, 6, 0, 0, 0, DateTimeKind.Utc),
            IsActive = true
        });
        var attempt = model.Entity<AccountEmailDeliveryAttempt>();
        attempt.ToTable("AccountEmailDeliveryAttempts", "dbo");
        attempt.HasIndex(x => x.CreatedAt);
        var audit = model.Entity<TrustAuditEvent>();
        audit.ToTable("TrustAuditEvents", "dbo");
        audit.Property(x => x.Action).HasMaxLength(80);
        audit.Property(x => x.Reason).HasMaxLength(1000);
        audit.HasIndex(x => new { x.TargetId, x.CreatedAt });
        var utc = new ValueConverter<DateTime, DateTime>(value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        foreach (var type in new[] { typeof(AppUser), typeof(AuthSession), typeof(AccountSecurityToken),
                     typeof(RevokedSessionFamily), typeof(AccountEmailOutbox), typeof(TrustAuditEvent),
                     typeof(AccountEmailDeliveryState), typeof(AccountEmailDeliveryAttempt) })
            foreach (var property in model.Model.FindEntityType(type)!.GetProperties()
                         .Where(x => x.ClrType == typeof(DateTime) || x.ClrType == typeof(DateTime?)))
                property.SetValueConverter(utc);
    }
}
