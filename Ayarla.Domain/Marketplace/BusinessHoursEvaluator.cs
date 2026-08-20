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
        var localTime = TimeOnly.FromDateTime(local.DateTime);
        var today = openingHours.SingleOrDefault(item => item.DayOfWeek == local.DayOfWeek);
        if (today is not null && IsOpenDuringOwnDay(today, localTime))
        {
            return true;
        }

        var previousDay = local.DayOfWeek == DayOfWeek.Sunday
            ? DayOfWeek.Saturday
            : (DayOfWeek)((int)local.DayOfWeek - 1);
        var previous = openingHours.SingleOrDefault(item => item.DayOfWeek == previousDay);
        return previous is not null && IsOpenFromPreviousDay(previous, localTime);
    }

    private static bool IsOpenDuringOwnDay(BusinessOpeningHour hours, TimeOnly localTime)
    {
        if (hours.IsClosed)
        {
            return false;
        }

        if (hours.IsOpen24Hours)
        {
            return true;
        }

        var opensAt = hours.OpensAt!.Value;
        var closesAt = hours.ClosesAt!.Value;
        return opensAt < closesAt
            ? localTime >= opensAt && localTime < closesAt
            : localTime >= opensAt;
    }

    private static bool IsOpenFromPreviousDay(BusinessOpeningHour hours, TimeOnly localTime)
    {
        if (hours.IsClosed || hours.IsOpen24Hours)
        {
            return false;
        }

        var opensAt = hours.OpensAt!.Value;
        var closesAt = hours.ClosesAt!.Value;
        return opensAt > closesAt && localTime < closesAt;
    }
}
