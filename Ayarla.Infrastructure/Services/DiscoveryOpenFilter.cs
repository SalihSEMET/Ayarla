using System.Linq.Expressions;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class DiscoveryOpenFilter
{
    // Only distinct zone identifiers are materialized, not businesses or their schedules.
    // The inline SQL TVF merges at most two local windows before UTC conversion.
    internal static Expression<Func<Business, bool>> Build(AppDbContext context,
        IEnumerable<string> zones, DateTimeOffset at)
    {
        Expression<Func<Business, bool>> result = _ => false;
        foreach (var zoneId in zones.Distinct())
        {
            TimeZoneInfo zone;
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { continue; }
            var windowsZone = TimeZoneInfo.TryConvertIanaIdToWindowsId(zone.Id, out var mapped) ? mapped! : zone.Id;
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
            var utc = at.UtcDateTime;
            Expression<Func<Business, bool>> clause = b => b.TimeZoneId == zoneId &&
                context.DiscoveryOpenAt(b.Id, utc, date, windowsZone).Any() &&
                !context.AvailabilityExceptions.IgnoreQueryFilters().Any(e => e.TenantId == b.TenantId &&
                    e.IsActive && e.Kind == AvailabilityExceptionKind.BusinessClosure &&
                    e.StartsAtUtc <= utc && e.EndsAtUtc > utc);
            var body = new ReplaceParameter(clause.Parameters[0], result.Parameters[0]).Visit(clause.Body)!;
            result = Expression.Lambda<Func<Business, bool>>(Expression.OrElse(result.Body, body), result.Parameters);
        }
        return result;
    }

    private sealed class ReplaceParameter(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
    { protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : base.VisitParameter(node); }
}
