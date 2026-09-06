using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Domain.Tests.Operations;

public sealed class EmployeeScheduleTests
{
    [Fact]
    public void Update_uses_the_supplied_utc_timestamp()
    {
        var schedule = EmployeeSchedule.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2030, 1, 2),
            new TimeOnly(9, 0),
            new TimeOnly(12, 0));
        var changedAtUtc = new DateTime(2030, 1, 1, 8, 30, 0, DateTimeKind.Utc);

        schedule.Update(
            new DateOnly(2030, 1, 3),
            new TimeOnly(10, 0),
            new TimeOnly(13, 0),
            "  Afternoon shift  ",
            changedAtUtc);

        Assert.Equal(new DateOnly(2030, 1, 3), schedule.WorkDate);
        Assert.Equal(new TimeOnly(10, 0), schedule.StartsAt);
        Assert.Equal(new TimeOnly(13, 0), schedule.EndsAt);
        Assert.Equal("Afternoon shift", schedule.Notes);
        Assert.Equal(changedAtUtc, schedule.UpdatedAt);
    }

    [Fact]
    public void Update_rejects_a_non_utc_timestamp()
    {
        var schedule = EmployeeSchedule.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2030, 1, 2),
            new TimeOnly(9, 0),
            new TimeOnly(12, 0));

        var exception = Assert.Throws<ArgumentException>(() => schedule.Update(
            new DateOnly(2030, 1, 3),
            new TimeOnly(10, 0),
            new TimeOnly(13, 0),
            notes: null,
            new DateTime(2030, 1, 1, 8, 30, 0, DateTimeKind.Local)));

        Assert.Equal("changedAtUtc", exception.ParamName);
    }
}
