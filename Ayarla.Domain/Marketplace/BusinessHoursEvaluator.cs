using Ayarla.Domain.Entities.Shared;

namespace Ayarla.Domain.Marketplace;

public static class BusinessHoursEvaluator
{
    public static bool IsOpenAt(
        IReadOnlyCollection<BusinessOpeningHour> openingHours,
        DateTimeOffset atUtc,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(openingHours);
        ArgumentNullException.ThrowIfNull(timeZone);

        var local = TimeZoneInfo.ConvertTime(atUtc, timeZone);
        var localDate = DateOnly.FromDateTime(local.DateTime);
        return GetOpenIntervals(openingHours, localDate, timeZone)
            .Any(interval => interval.StartAtUtc <= atUtc && atUtc < interval.EndAtUtc);
    }

    public static bool IsOpenThroughout(
        IReadOnlyCollection<BusinessOpeningHour> openingHours,
        DateTimeOffset startAtUtc,
        DateTimeOffset endAtUtc,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(openingHours);
        ArgumentNullException.ThrowIfNull(timeZone);

        if (endAtUtc <= startAtUtc)
        {
            throw new ArgumentException(
                "Business-hours interval end must be after its start.",
                nameof(endAtUtc));
        }

        var localStart = TimeZoneInfo.ConvertTime(startAtUtc, timeZone);
        var localEnd = TimeZoneInfo.ConvertTime(endAtUtc, timeZone);
        var firstLocalDate = DateOnly.FromDateTime(localStart.DateTime);
        var lastLocalDate = DateOnly.FromDateTime(localEnd.DateTime);
        var intervals = new List<BusinessOpenInterval>();

        for (var dayNumber = firstLocalDate.DayNumber;
             dayNumber <= lastLocalDate.DayNumber;
             dayNumber++)
        {
            intervals.AddRange(GetOpenIntervals(
                openingHours,
                DateOnly.FromDayNumber(dayNumber),
                timeZone));
        }

        return MergeIntervals(intervals)
            .Any(interval => interval.Covers(startAtUtc, endAtUtc));
    }

    public static IReadOnlyList<BusinessOpenInterval> GetOpenIntervals(
        IReadOnlyCollection<BusinessOpeningHour> openingHours,
        DateOnly localDate,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(openingHours);
        ArgumentNullException.ThrowIfNull(timeZone);

        var localDayStart = DateTime.SpecifyKind(
            localDate.ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Unspecified);
        var localDayEnd = localDayStart.AddDays(1);
        var localIntervals = new List<LocalOpenInterval>(2);

        var previous = openingHours.SingleOrDefault(item =>
            item.IsActive &&
            item.DayOfWeek == PreviousDay(localDate.DayOfWeek));
        if (previous is not null && IsOvernight(previous))
        {
            localIntervals.Add(new LocalOpenInterval(
                localDayStart,
                localDate.ToDateTime(previous.ClosesAt!.Value)));
        }

        var today = openingHours.SingleOrDefault(item =>
            item.IsActive &&
            item.DayOfWeek == localDate.DayOfWeek);
        if (today is not null && !today.IsClosed)
        {
            if (today.IsOpen24Hours)
            {
                localIntervals.Add(new LocalOpenInterval(localDayStart, localDayEnd));
            }
            else
            {
                var opensAt = today.OpensAt!.Value;
                var closesAt = today.ClosesAt!.Value;
                localIntervals.Add(new LocalOpenInterval(
                    localDate.ToDateTime(opensAt),
                    opensAt < closesAt
                        ? localDate.ToDateTime(closesAt)
                        : localDayEnd));
            }
        }

        return MergeLocalIntervals(localIntervals)
            .Select(interval => new BusinessOpenInterval(
                ConvertLocalToUtc(interval.Start, timeZone),
                ConvertLocalToUtc(interval.End, timeZone)))
            .ToArray();
    }

    private static IReadOnlyList<LocalOpenInterval> MergeLocalIntervals(
        IReadOnlyCollection<LocalOpenInterval> intervals)
    {
        var ordered = intervals
            .Where(interval => interval.End > interval.Start)
            .OrderBy(interval => interval.Start)
            .ToArray();
        if (ordered.Length == 0)
        {
            return [];
        }

        var merged = new List<LocalOpenInterval>(ordered.Length) { ordered[0] };
        foreach (var interval in ordered.Skip(1))
        {
            var current = merged[^1];
            if (interval.Start <= current.End)
            {
                merged[^1] = current with { End = Max(current.End, interval.End) };
            }
            else
            {
                merged.Add(interval);
            }
        }

        return merged;
    }

    private static IReadOnlyList<BusinessOpenInterval> MergeIntervals(
        IReadOnlyCollection<BusinessOpenInterval> intervals)
    {
        var ordered = intervals.OrderBy(interval => interval.StartAtUtc).ToArray();
        if (ordered.Length == 0)
        {
            return [];
        }

        var merged = new List<BusinessOpenInterval>(ordered.Length) { ordered[0] };
        foreach (var interval in ordered.Skip(1))
        {
            var current = merged[^1];
            if (interval.StartAtUtc <= current.EndAtUtc)
            {
                merged[^1] = current with
                {
                    EndAtUtc = Max(current.EndAtUtc, interval.EndAtUtc)
                };
            }
            else
            {
                merged.Add(interval);
            }
        }

        return merged;
    }

    private static DateTimeOffset ConvertLocalToUtc(
        DateTime local,
        TimeZoneInfo timeZone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(local))
        {
            throw new InvalidOperationException(
                "The business opening hours contain a time skipped by daylight saving.");
        }

        if (timeZone.IsAmbiguousTime(local))
        {
            var offset = timeZone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, offset).ToUniversalTime();
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timeZone));
    }

    private static bool IsOvernight(BusinessOpeningHour hours) =>
        !hours.IsClosed &&
        !hours.IsOpen24Hours &&
        hours.OpensAt!.Value > hours.ClosesAt!.Value;

    private static DayOfWeek PreviousDay(DayOfWeek dayOfWeek) =>
        dayOfWeek == DayOfWeek.Sunday
            ? DayOfWeek.Saturday
            : (DayOfWeek)((int)dayOfWeek - 1);

    private static DateTime Max(DateTime first, DateTime second) =>
        first >= second ? first : second;

    private static DateTimeOffset Max(DateTimeOffset first, DateTimeOffset second) =>
        first >= second ? first : second;

    private readonly record struct LocalOpenInterval(DateTime Start, DateTime End);
}
