using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Marketplace;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

/// <summary>The same half-open local-day window is used for availability, admission and expiry.</summary>
internal static class QueueWindowResolver
{
    public static QueueWindow Resolve(
        Business business,
        EmployeeServiceEntity service,
        EmployeeQueuePolicy? policy,
        IReadOnlyCollection<EmployeeSchedule> schedules,
        DateTime nowUtc,
        IReadOnlyCollection<AvailabilityException>? exceptions = null)
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone);
        var date = DateOnly.FromDateTime(localNow);
        if (policy is null || !policy.IsActive || !service.IsActive ||
            service.ApprovalStatus != ServiceApprovalStatus.Approved)
        {
            return new QueueWindow(date, null, null, null, "queue-disabled");
        }

        var period = policy.ResolvePeriod(TimeOnly.FromDateTime(localNow));
        var relevantExceptions = (exceptions ?? []).Where(x => x.IsActive && x.TenantId == business.TenantId &&
            (x.EmployeeId == null || x.EmployeeId == service.EmployeeId)).ToArray();
        if (relevantExceptions.Any(x => x.Overlaps(nowUtc, nowUtc.AddTicks(1))))
            return new QueueWindow(date, period, null, null,
                relevantExceptions.Any(x => x.EmployeeId == null && x.Overlaps(nowUtc, nowUtc.AddTicks(1))) ? "business-closed" : "employee-unavailable");
        if (!business.IsActive || !business.Tenant.IsActive)
        {
            return new QueueWindow(date, period, null, null, "business-closed");
        }

        var openInterval = BusinessHoursEvaluator.GetOpenIntervals(
                business.OpeningHours.ToArray(), date, timeZone)
            .Where(interval =>
                interval.StartAtUtc.UtcDateTime <= nowUtc && nowUtc < interval.EndAtUtc.UtcDateTime)
            .Select(interval => (BusinessOpenInterval?)interval)
            .FirstOrDefault();
        if (openInterval is null)
        {
            return new QueueWindow(date, period, null, null, "business-closed");
        }

        if (!service.Employee.IsActive)
        {
            return new QueueWindow(date, period, null, null, "employee-unavailable");
        }

        var scheduleIntervals = schedules
            .Where(schedule => schedule.IsActive && schedule.WorkDate == date)
            .Select(schedule => new LocalInterval(
                ConvertLocalToUtc(date, schedule.StartsAt, timeZone),
                ConvertLocalToUtc(date, schedule.EndsAt, timeZone)))
            .OrderBy(interval => interval.Start)
            .ToList();
        // Adjacent shifts form a continuous window; a real break still closes the queue.
        var merged = new List<LocalInterval>();
        foreach (var interval in scheduleIntervals)
        {
            if (merged.Count > 0 && interval.Start <= merged[^1].End)
            {
                merged[^1] = merged[^1] with { End = Max(merged[^1].End, interval.End) };
            }
            else
            {
                merged.Add(interval);
            }
        }

        var activeShift = merged.FirstOrDefault(interval => interval.Start <= nowUtc && nowUtc < interval.End);
        if (activeShift is null)
        {
            return new QueueWindow(date, period, null, null, "employee-unavailable");
        }

        var dayStart = ConvertLocalToUtc(date, TimeOnly.MinValue, timeZone);
        var dayEnd = ConvertLocalToUtc(date.AddDays(1), TimeOnly.MinValue, timeZone);
        var policyStart = dayStart;
        var policyEnd = dayEnd;
        if (policy.CapacityMode == QueueCapacityMode.SplitDay)
        {
            var boundary = ConvertLocalToUtc(date, policy.AfternoonStartsAt!.Value, timeZone);
            if (period == QueuePeriod.Morning)
            {
                policyEnd = boundary;
            }
            else
            {
                policyStart = boundary;
            }
        }

        var end = Min(Min(policyEnd, activeShift.End), openInterval.Value.EndAtUtc.UtcDateTime);
        var nextException = relevantExceptions.Where(x => x.StartsAtUtc > nowUtc && x.StartsAtUtc < end)
            .Select(x => (DateTime?)x.StartsAtUtc).Min();
        if (nextException.HasValue) end = nextException.Value;
        return new QueueWindow(
            date,
            period,
            Max(Max(policyStart, activeShift.Start), openInterval.Value.StartAtUtc.UtcDateTime),
            end,
            null);
    }

    private static DateTime ConvertLocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(local))
        {
            throw new InvalidOperationException("Queue hours include a time skipped by daylight saving.");
        }

        return timeZone.IsAmbiguousTime(local)
            ? new DateTimeOffset(local, timeZone.GetAmbiguousTimeOffsets(local).Max()).UtcDateTime
            : TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    private static DateTime Max(DateTime first, DateTime second) => first >= second ? first : second;
    private static DateTime Min(DateTime first, DateTime second) => first <= second ? first : second;
    private sealed record LocalInterval(DateTime Start, DateTime End);
}

internal sealed record QueueWindow(
    DateOnly LocalDate,
    QueuePeriod? Period,
    DateTime? StartsAtUtc,
    DateTime? EndsAtUtc,
    string? UnavailableReason)
{
    public bool IsOpen => UnavailableReason is null && StartsAtUtc.HasValue && EndsAtUtc.HasValue;
}
