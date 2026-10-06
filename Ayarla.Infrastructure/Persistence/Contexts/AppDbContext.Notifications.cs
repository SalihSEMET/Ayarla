using Ayarla.Domain.Entities.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<NotificationOutbox> NotificationOutbox => Set<NotificationOutbox>();
    public DbSet<NotificationPushReceipt> NotificationPushReceipts => Set<NotificationPushReceipt>();

    private static void ConfigureNotificationModel(ModelBuilder model)
    {
        var inbox = model.Entity<UserNotification>();
        inbox.ToTable("UserNotifications", "dbo", table =>
            table.HasCheckConstraint("CK_UserNotifications_Category", "[Category] IN ('appointments','queue','chat')"));
        inbox.Property(x => x.Category).HasMaxLength(20);
        inbox.Property(x => x.Type).HasMaxLength(80);
        inbox.Property(x => x.Title).HasMaxLength(150);
        inbox.Property(x => x.Body).HasMaxLength(500);
        inbox.Property(x => x.TargetUrl).HasMaxLength(200);
        inbox.Property(x => x.IdempotencyKey).HasMaxLength(200);
        inbox.Property(x => x.DataJson).HasMaxLength(4000);
        inbox.Property(x => x.RowVersion).IsRowVersion();
        inbox.HasIndex(x => new { x.RecipientUserId, x.IdempotencyKey }).IsUnique();
        inbox.HasIndex(x => new { x.RecipientUserId, x.OccurredAtUtc, x.Id });
        inbox.HasIndex(x => new { x.RecipientUserId, x.ReadAtUtc });
        // No FK to Users: notification insertion must not invert the user/employee
        // booking lock order. Recipients come exclusively from trusted domain producers.

        var preference = model.Entity<NotificationPreference>();
        preference.ToTable("NotificationPreferences", "dbo", table =>
            table.HasCheckConstraint("CK_NotificationPreferences_Category", "[Category] IN ('appointments','queue','chat')"));
        preference.Property(x => x.Category).HasMaxLength(20);
        preference.HasIndex(x => new { x.UserId, x.Category }).IsUnique();

        var outbox = model.Entity<NotificationOutbox>();
        outbox.ToTable("NotificationOutbox", "dbo", table =>
        {
            table.HasCheckConstraint("CK_NotificationOutbox_Channel", "[Channel] IN (1,2)");
            table.HasCheckConstraint("CK_NotificationOutbox_Status", "[Status] BETWEEN 1 AND 6 AND [AttemptCount] >= 0");
        });
        outbox.Property(x => x.LastErrorCode).HasMaxLength(80);
        outbox.Property(x => x.RowVersion).IsRowVersion();
        outbox.HasOne(x => x.Notification).WithMany().HasForeignKey(x => x.NotificationId);
        outbox.HasIndex(x => new { x.NotificationId, x.Channel }).IsUnique();
        outbox.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });

        var receipt = model.Entity<NotificationPushReceipt>();
        receipt.ToTable("NotificationPushReceipts", "dbo", table =>
            table.HasCheckConstraint("CK_NotificationPushReceipts_Status", "[Status] BETWEEN 1 AND 5 AND [CheckCount] >= 0"));
        receipt.Property(x => x.TokenFingerprint).HasMaxLength(64);
        receipt.Property(x => x.TicketId).HasMaxLength(200);
        receipt.Property(x => x.LastErrorCode).HasMaxLength(80);
        receipt.Property(x => x.RowVersion).IsRowVersion();
        receipt.HasOne(x => x.Outbox).WithMany().HasForeignKey(x => x.OutboxId);
        receipt.HasIndex(x => new { x.OutboxId, x.DevicePushTokenId }).IsUnique();
        receipt.HasIndex(x => x.TicketId).IsUnique().HasFilter("[TicketId] IS NOT NULL");
        receipt.HasIndex(x => new { x.Status, x.NextCheckAtUtc });
        var utc = new ValueConverter<DateTime, DateTime>(value => value,
            value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        foreach (var entity in new[] { typeof(UserNotification), typeof(NotificationOutbox), typeof(NotificationPushReceipt) })
            foreach (var property in model.Model.FindEntityType(entity)!.GetProperties()
                .Where(x => x.ClrType == typeof(DateTime) || x.ClrType == typeof(DateTime?)))
                property.SetValueConverter(utc);
    }
}
