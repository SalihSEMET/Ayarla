using Ayarla.Domain.Entities.Shared;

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
}
