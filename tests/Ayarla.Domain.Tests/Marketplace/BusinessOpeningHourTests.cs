using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Marketplace;

namespace Ayarla.Domain.Tests.Marketplace;

public sealed class BusinessOpeningHourTests
{
    [Fact]
    public void Opening_hours_expose_unambiguous_closed_regular_and_twenty_four_hour_states()
    {
        var businessId = Guid.CreateVersion7();

        var closed = BusinessOpeningHour.CreateClosed(businessId, DayOfWeek.Sunday);
        var regular = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(9, 0),
            new TimeOnly(18, 0));
        var alwaysOpen = BusinessOpeningHour.CreateOpen24Hours(
            businessId,
            DayOfWeek.Saturday);

        Assert.True(closed.IsClosed);
        Assert.Null(closed.OpensAt);
        Assert.False(regular.IsClosed);
        Assert.False(regular.IsOpen24Hours);
        Assert.Equal(new TimeOnly(9, 0), regular.OpensAt);
        Assert.True(alwaysOpen.IsOpen24Hours);
        Assert.Null(alwaysOpen.OpensAt);
    }

    [Fact]
    public void Regular_opening_hours_support_overnight_ranges_but_reject_equal_times()
    {
        var businessId = Guid.CreateVersion7();
        var overnight = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Friday,
            new TimeOnly(20, 0),
            new TimeOnly(2, 0));

        Assert.True(overnight.ClosesAt < overnight.OpensAt);
        Assert.Throws<ArgumentException>(() => BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Friday,
            new TimeOnly(10, 0),
            new TimeOnly(10, 0)));
    }

    [Fact]
    public void Opening_hours_require_a_business_and_valid_day()
    {
        Assert.Throws<ArgumentException>(() =>
            BusinessOpeningHour.CreateClosed(Guid.Empty, DayOfWeek.Monday));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BusinessOpeningHour.CreateClosed(Guid.CreateVersion7(), (DayOfWeek)7));
    }

    [Fact]
    public void Open_evaluation_handles_twenty_four_hour_and_overnight_ranges()
    {
        var businessId = Guid.CreateVersion7();
        var mondayAlwaysOpen = BusinessOpeningHour.CreateOpen24Hours(
            businessId,
            DayOfWeek.Monday);
        var mondayNight = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(20, 0),
            new TimeOnly(2, 0));

        Assert.True(BusinessHoursEvaluator.IsOpenAt(
            [mondayAlwaysOpen],
            new DateTimeOffset(2030, 1, 7, 12, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.True(BusinessHoursEvaluator.IsOpenAt(
            [mondayNight],
            new DateTimeOffset(2030, 1, 8, 1, 59, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.False(BusinessHoursEvaluator.IsOpenAt(
            [mondayNight],
            new DateTimeOffset(2030, 1, 8, 2, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
    }

    [Fact]
    public void Interval_coverage_uses_the_business_local_day_for_regular_hours()
    {
        var businessId = Guid.CreateVersion7();
        var timeZone = TimeZoneInfo.CreateCustomTimeZone(
            "Ayarla-Test-UTC-Plus-3",
            TimeSpan.FromHours(3),
            "Ayarla test time zone",
            "Ayarla test time zone");
        var monday = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(9, 0),
            new TimeOnly(18, 0));

        Assert.True(BusinessHoursEvaluator.IsOpenThroughout(
            [monday],
            new DateTimeOffset(2030, 1, 7, 6, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 7, 0, 0, TimeSpan.Zero),
            timeZone));
        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [monday],
            new DateTimeOffset(2030, 1, 7, 5, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 6, 30, 0, TimeSpan.Zero),
            timeZone));
    }

    [Fact]
    public void Interval_coverage_rejects_closed_days_and_missing_hours()
    {
        var businessId = Guid.CreateVersion7();
        var startAtUtc = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var endAtUtc = startAtUtc.AddHours(1);
        var closedMonday = BusinessOpeningHour.CreateClosed(
            businessId,
            DayOfWeek.Monday);

        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [],
            startAtUtc,
            endAtUtc,
            TimeZoneInfo.Utc));
        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [closedMonday],
            startAtUtc,
            endAtUtc,
            TimeZoneInfo.Utc));
    }

    [Fact]
    public void Interval_coverage_accepts_an_entire_twenty_four_hour_day()
    {
        var businessId = Guid.CreateVersion7();
        var monday = BusinessOpeningHour.CreateOpen24Hours(
            businessId,
            DayOfWeek.Monday);

        Assert.True(BusinessHoursEvaluator.IsOpenThroughout(
            [monday],
            new DateTimeOffset(2030, 1, 7, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 8, 0, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
    }

    [Fact]
    public void Interval_coverage_handles_own_day_and_previous_day_overnight_segments()
    {
        var businessId = Guid.CreateVersion7();
        var mondayNight = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(20, 0),
            new TimeOnly(2, 0));

        Assert.True(BusinessHoursEvaluator.IsOpenThroughout(
            [mondayNight],
            new DateTimeOffset(2030, 1, 7, 21, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 23, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.True(BusinessHoursEvaluator.IsOpenThroughout(
            [mondayNight],
            new DateTimeOffset(2030, 1, 8, 0, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 8, 1, 30, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [mondayNight],
            new DateTimeOffset(2030, 1, 8, 1, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 8, 2, 30, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
    }

    [Fact]
    public void Interval_coverage_rejects_a_reservation_buffer_beyond_closing()
    {
        var businessId = Guid.CreateVersion7();
        var monday = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(9, 0),
            new TimeOnly(17, 0));

        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [monday],
            new DateTimeOffset(2030, 1, 7, 16, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 17, 15, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
    }

    [Fact]
    public void Interval_coverage_does_not_bridge_a_gap_between_open_segments()
    {
        var businessId = Guid.CreateVersion7();
        var sundayNight = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Sunday,
            new TimeOnly(20, 0),
            new TimeOnly(2, 0));
        var monday = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(3, 0),
            new TimeOnly(6, 0));

        Assert.True(BusinessHoursEvaluator.IsOpenAt(
            [sundayNight, monday],
            new DateTimeOffset(2030, 1, 7, 1, 30, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.True(BusinessHoursEvaluator.IsOpenAt(
            [sundayNight, monday],
            new DateTimeOffset(2030, 1, 7, 3, 30, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
        Assert.False(BusinessHoursEvaluator.IsOpenThroughout(
            [sundayNight, monday],
            new DateTimeOffset(2030, 1, 7, 1, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 3, 30, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Adjacent_or_overlapping_open_segments_are_merged(int overnightClosesAtHour)
    {
        var businessId = Guid.CreateVersion7();
        var sundayNight = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Sunday,
            new TimeOnly(20, 0),
            new TimeOnly(overnightClosesAtHour, 0));
        var monday = BusinessOpeningHour.CreateOpen(
            businessId,
            DayOfWeek.Monday,
            new TimeOnly(3, 0),
            new TimeOnly(6, 0));

        var intervals = BusinessHoursEvaluator.GetOpenIntervals(
            [sundayNight, monday],
            new DateOnly(2030, 1, 7),
            TimeZoneInfo.Utc);

        var interval = Assert.Single(intervals);
        Assert.Equal(
            new DateTimeOffset(2030, 1, 7, 0, 0, 0, TimeSpan.Zero),
            interval.StartAtUtc);
        Assert.Equal(
            new DateTimeOffset(2030, 1, 7, 6, 0, 0, TimeSpan.Zero),
            interval.EndAtUtc);
        Assert.True(interval.Covers(
            new DateTimeOffset(2030, 1, 7, 1, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 7, 5, 0, 0, TimeSpan.Zero)));
    }
}
