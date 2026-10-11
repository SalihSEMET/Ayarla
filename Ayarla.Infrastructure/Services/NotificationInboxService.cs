using System.Globalization;
using System.Text;
using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class NotificationInboxService(AppDbContext context, TimeProvider clock) : INotificationInboxService
{
    public static readonly string[] Categories = ["appointments", "queue", "chat"];

    public static NotificationInboxDto ToDto(UserNotification item, string timeZoneId = "Europe/Istanbul") => new(
        item.Id, item.IdempotencyKey, item.Category, item.Type, item.Title, item.Body,
        item.TargetUrl, item.ActorUserId, item.OccurredAtUtc, item.ReadAtUtc, item.RecipientUserId,
        TimeZoneId: timeZoneId);

    public async Task<NotificationInboxPage> GetAsync(Guid userId, string? cursor, int limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > 100) throw new ArgumentException("Limit must be between 1 and 100.");
        var query = context.UserNotifications.AsNoTracking().Where(x => x.IsActive && x.RecipientUserId == userId);
        if (cursor is not null)
        {
            var (at, id) = DecodeCursor(cursor);
            query = query.Where(x => x.OccurredAtUtc < at || (x.OccurredAtUtc == at && x.Id.CompareTo(id) < 0));
        }
        var items = await query.OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var more = items.Count > limit;
        var page = items.Take(limit).ToArray();
        var tenantIds = page.Where(item => item.TenantId.HasValue).Select(item => item.TenantId!.Value).Distinct().ToArray();
        var timeZones = await context.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Where(business => tenantIds.Contains(business.TenantId))
            .ToDictionaryAsync(business => business.TenantId, business => business.TimeZoneId, cancellationToken);
        return new NotificationInboxPage(page.Select(item => ToDto(item,
            item.TenantId.HasValue ? timeZones.GetValueOrDefault(item.TenantId.Value, "Europe/Istanbul") : "Europe/Istanbul")).ToArray(),
            more ? EncodeCursor(page[^1]) : null, await UnreadCountAsync(userId, cancellationToken));
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken) =>
        context.UserNotifications.CountAsync(x => x.IsActive && x.RecipientUserId == userId && x.ReadAtUtc == null, cancellationToken);

    public async Task ReadAsync(Guid userId, Guid? notificationId, Guid? conversationId, CancellationToken cancellationToken)
    {
        var query = context.UserNotifications.Where(x => x.IsActive && x.RecipientUserId == userId && x.ReadAtUtc == null);
        if (notificationId.HasValue) query = query.Where(x => x.Id == notificationId.Value);
        if (conversationId.HasValue) query = query.Where(x => x.ConversationId == conversationId.Value);
        var now = clock.GetUtcNow().UtcDateTime;
        await query.ExecuteUpdateAsync(update => update.SetProperty(x => x.ReadAtUtc, now), cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationPreferenceDto>> PreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var items = await context.NotificationPreferences.AsNoTracking().Where(x => x.UserId == userId).ToListAsync(cancellationToken);
        return Categories.Select(category => new NotificationPreferenceDto(category,
            items.FirstOrDefault(x => x.Category == category)?.PushEnabled ?? true)).ToArray();
    }

    public async Task UpdatePreferenceAsync(Guid userId, NotificationPreferenceDto request, CancellationToken cancellationToken)
    {
        if (!Categories.Contains(request.Category)) throw new ArgumentException("Unknown notification category.");
        // Serialize first creation too: two simultaneous requests cannot race the unique key.
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        // Schema comes only from a validated server slot; values remain parameters.
        var table = context.QualifiedTable("dbo", "NotificationPreferences");
        var sql = "SELECT * FROM " + table + " WITH (UPDLOCK, HOLDLOCK) WHERE [UserId] = {0} AND [Category] = {1}";
        var preference = await context.NotificationPreferences.FromSqlRaw(sql, userId, request.Category)
            .SingleOrDefaultAsync(cancellationToken);
        if (preference is null)
        {
            preference = new NotificationPreference { UserId = userId, Category = request.Category };
            context.NotificationPreferences.Add(preference);
        }
        preference.PushEnabled = request.PushEnabled;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static string EncodeCursor(UserNotification item) => Convert.ToBase64String(
        Encoding.UTF8.GetBytes($"{item.OccurredAtUtc.Ticks.ToString(CultureInfo.InvariantCulture)}:{item.Id:N}"));

    private static (DateTime, Guid) DecodeCursor(string cursor)
    {
        if (cursor.Length > 160) throw new ArgumentException("Invalid notification cursor.");
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            if (parts.Length != 2) throw new FormatException();
            return (new DateTime(long.Parse(parts[0], CultureInfo.InvariantCulture), DateTimeKind.Utc), Guid.ParseExact(parts[1], "N"));
        }
        catch (Exception error) when (error is FormatException or ArgumentOutOfRangeException or OverflowException)
        { throw new ArgumentException("Invalid notification cursor."); }
    }
}
