using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class QueuePolicyTests
{
    [Fact]
    public void Daily_policy_uses_one_period_and_validated_quota()
    {
        var policy = EmployeeQueuePolicy.CreateDaily(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            25);

        Assert.Equal(QueueCapacityMode.Daily, policy.CapacityMode);
        Assert.Equal(QueuePeriod.Daily, policy.ResolvePeriod(new TimeOnly(16, 0)));
        Assert.Equal(25, policy.GetQuota(QueuePeriod.Daily));
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.ConfigureDaily(0));
    }

    [Fact]
    public void Split_policy_resolves_morning_and_afternoon_capacities()
    {
        var policy = EmployeeQueuePolicy.CreateDaily(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            25);

        policy.ConfigureSplitDay(8, 12, new TimeOnly(13, 30));

        Assert.Equal(QueuePeriod.Morning, policy.ResolvePeriod(new TimeOnly(13, 29)));
        Assert.Equal(QueuePeriod.Afternoon, policy.ResolvePeriod(new TimeOnly(13, 30)));
        Assert.Equal(8, policy.GetQuota(QueuePeriod.Morning));
        Assert.Equal(12, policy.GetQuota(QueuePeriod.Afternoon));
        Assert.Null(policy.DailyQuota);
    }

    [Fact]
    public void Waiting_entry_can_be_cancelled_only_once()
    {
        var entry = QueueEntry.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2030, 1, 2),
            QueuePeriod.Daily,
            7,
            new DateTime(2030, 1, 2, 7, 0, 0, DateTimeKind.Utc));

        entry.Cancel(new DateTime(2030, 1, 2, 7, 5, 0, DateTimeKind.Utc));

        Assert.Equal(QueueEntryStatus.Cancelled, entry.Status);
        Assert.NotNull(entry.CancelledAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            entry.Cancel(new DateTime(2030, 1, 2, 7, 6, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Queue_entry_follows_call_start_complete_lifecycle()
    {
        var entry = QueueEntry.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2030, 1, 2),
            QueuePeriod.Daily,
            1,
            new DateTime(2030, 1, 2, 7, 0, 0, DateTimeKind.Utc));

        entry.Call(new DateTime(2030, 1, 2, 7, 5, 0, DateTimeKind.Utc));
        Assert.Equal(QueueEntryStatus.Called, entry.Status);
        entry.StartService(new DateTime(2030, 1, 2, 7, 6, 0, DateTimeKind.Utc));
        Assert.Equal(QueueEntryStatus.Serving, entry.Status);
        entry.Complete(new DateTime(2030, 1, 2, 7, 30, 0, DateTimeKind.Utc));

        Assert.Equal(QueueEntryStatus.Completed, entry.Status);
        Assert.NotNull(entry.CalledAtUtc);
        Assert.NotNull(entry.ServiceStartedAtUtc);
        Assert.NotNull(entry.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            entry.Call(new DateTime(2030, 1, 2, 7, 31, 0, DateTimeKind.Utc)));
    }
}
