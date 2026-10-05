using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class QueueEntryLifecycleTests
{
    private static readonly DateTime JoinedAtUtc =
        new(2030, 1, 2, 7, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Joining_initializes_the_wait_order_and_immutable_window()
    {
        var entry = Create();

        Assert.Equal(JoinedAtUtc, entry.JoinedAtUtc);
        Assert.Equal(JoinedAtUtc, entry.WaitingSinceUtc);
        Assert.Equal(JoinedAtUtc, entry.CreatedAt);
        Assert.Equal(JoinedAtUtc.AddMinutes(10), entry.WindowEndsAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            entry.InitializeWindow(JoinedAtUtc.AddHours(1)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Joining_rejects_a_window_that_does_not_extend_after_joining(int endOffsetMinutes)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(windowEndsAtUtc: JoinedAtUtc.AddMinutes(endOffsetMinutes)));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Joining_rejects_non_utc_timestamps(DateTimeKind kind)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(joinedAtUtc: DateTime.SpecifyKind(JoinedAtUtc, kind)));
        Assert.Throws<ArgumentException>(() =>
            Create(windowEndsAtUtc: DateTime.SpecifyKind(JoinedAtUtc.AddMinutes(10), kind)));
    }

    [Fact]
    public void Legacy_window_can_be_initialized_before_expiring_a_historical_entry()
    {
        var entry = CreateLegacy();

        entry.InitializeWindow(JoinedAtUtc.AddMinutes(10));
        entry.Expire(JoinedAtUtc.AddDays(1));

        Assert.Equal(QueueEntryStatus.Expired, entry.Status);
        Assert.Equal(JoinedAtUtc.AddDays(1), entry.ExpiredAtUtc);
    }

    [Fact]
    public void Legacy_entry_with_no_reconstructable_window_can_expire()
    {
        var entry = CreateLegacy();

        entry.Expire(JoinedAtUtc.AddDays(1));

        Assert.Null(entry.WindowEndsAtUtc);
        Assert.Equal(QueueEntryStatus.Expired, entry.Status);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Calling_and_recalling_require_a_positive_timeout(int timeoutMinutes)
    {
        var entry = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            entry.Call(JoinedAtUtc.AddMinutes(1), timeoutMinutes));
        Assert.Equal(QueueEntryStatus.Waiting, entry.Status);
        Assert.Null(entry.CalledAtUtc);

        entry.Call(JoinedAtUtc.AddMinutes(1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            entry.Recall(JoinedAtUtc.AddMinutes(2), timeoutMinutes));
        Assert.Equal(JoinedAtUtc.AddMinutes(1), entry.CalledAtUtc);
        Assert.Equal(JoinedAtUtc.AddMinutes(6), entry.CalledExpiresAtUtc);
    }

    [Fact]
    public void Call_deadline_uses_the_timeout_and_never_extends_past_the_window()
    {
        var entry = Create();
        entry.Call(JoinedAtUtc.AddMinutes(1), timeoutMinutes: 2);
        Assert.Equal(JoinedAtUtc.AddMinutes(3), entry.CalledExpiresAtUtc);

        entry.Recall(JoinedAtUtc.AddMinutes(2), timeoutMinutes: 30);

        Assert.Equal(JoinedAtUtc.AddMinutes(2), entry.CalledAtUtc);
        Assert.Equal(JoinedAtUtc.AddMinutes(10), entry.CalledExpiresAtUtc);
        Assert.Equal(QueueEntryStatus.Called, entry.Status);
    }

    [Fact]
    public void Recalling_refreshes_the_arrival_deadline()
    {
        var entry = Create();
        entry.Call(JoinedAtUtc.AddMinutes(1), timeoutMinutes: 2);
        entry.Recall(JoinedAtUtc.AddMinutes(2), timeoutMinutes: 3);

        entry.StartService(JoinedAtUtc.AddMinutes(4));

        Assert.Equal(QueueEntryStatus.Serving, entry.Status);
        Assert.Equal(JoinedAtUtc.AddMinutes(5), entry.CalledExpiresAtUtc);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Call_deadline_is_exclusive_for_starting_service(int ticksFromDeadline)
    {
        var entry = Create();
        entry.Call(JoinedAtUtc.AddMinutes(1), timeoutMinutes: 2);
        var requestedAt = JoinedAtUtc.AddMinutes(3).AddTicks(ticksFromDeadline);

        if (ticksFromDeadline < 0)
        {
            entry.StartService(requestedAt);
            Assert.Equal(QueueEntryStatus.Serving, entry.Status);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => entry.StartService(requestedAt));
            Assert.Equal(QueueEntryStatus.Called, entry.Status);
            Assert.Null(entry.ServiceStartedAtUtc);
        }
    }

    [Fact]
    public void Returning_to_the_queue_preserves_the_ticket_and_moves_the_wait_order_to_the_tail()
    {
        var first = Create(queueNumber: 1);
        var second = Create(queueNumber: 2, joinedAtUtc: JoinedAtUtc.AddMinutes(1));
        first.Call(JoinedAtUtc.AddMinutes(2));

        first.ReturnToQueue(JoinedAtUtc.AddMinutes(3));

        Assert.Equal(1, first.QueueNumber);
        Assert.Equal(JoinedAtUtc, first.JoinedAtUtc);
        Assert.Equal(JoinedAtUtc.AddMinutes(3), first.WaitingSinceUtc);
        Assert.Null(first.CalledAtUtc);
        Assert.Null(first.CalledExpiresAtUtc);
        Assert.Equal(QueueEntryStatus.Waiting, first.Status);
        Assert.Equal(second.Id, new[] { first, second }.OrderBy(x => x.WaitingSinceUtc).First().Id);

        first.Call(JoinedAtUtc.AddMinutes(4), timeoutMinutes: 2);
        Assert.Equal(JoinedAtUtc.AddMinutes(6), first.CalledExpiresAtUtc);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void Called_customer_can_be_marked_as_no_show_manually_or_after_timeout(int minute)
    {
        var entry = Create();
        entry.Call(JoinedAtUtc.AddMinutes(1));

        entry.MarkNoShow(JoinedAtUtc.AddMinutes(minute));

        Assert.Equal(QueueEntryStatus.NoShow, entry.Status);
        Assert.Equal(JoinedAtUtc.AddMinutes(minute), entry.NoShowAtUtc);
        Assert.Null(entry.ExpiredAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            entry.ReturnToQueue(JoinedAtUtc.AddMinutes(minute)));
        Assert.Throws<InvalidOperationException>(() =>
            entry.StartService(JoinedAtUtc.AddMinutes(minute)));
    }

    [Theory]
    [InlineData(QueueEntryStatus.Waiting)]
    [InlineData(QueueEntryStatus.Called)]
    public void Window_expiry_occurs_at_the_boundary_and_not_before(QueueEntryStatus initialStatus)
    {
        var entry = Create();
        if (initialStatus == QueueEntryStatus.Called)
        {
            entry.Call(JoinedAtUtc.AddMinutes(1));
        }

        Assert.Throws<InvalidOperationException>(() =>
            entry.Expire(JoinedAtUtc.AddMinutes(10).AddTicks(-1)));
        Assert.Equal(initialStatus, entry.Status);
        Assert.Null(entry.ExpiredAtUtc);

        entry.Expire(JoinedAtUtc.AddMinutes(10));

        Assert.Equal(QueueEntryStatus.Expired, entry.Status);
        Assert.Equal(JoinedAtUtc.AddMinutes(10), entry.ExpiredAtUtc);
        Assert.Equal(JoinedAtUtc.AddMinutes(10), entry.UpdatedAt);
    }

    [Theory]
    [InlineData("call")]
    [InlineData("recall")]
    [InlineData("return")]
    [InlineData("start")]
    public void Operational_actions_cannot_continue_at_the_window_end(string operation)
    {
        var entry = Prepare(operation);
        var originalStatus = entry.Status;

        Assert.Throws<InvalidOperationException>(() =>
            Apply(entry, operation, JoinedAtUtc.AddMinutes(10)));

        Assert.Equal(originalStatus, entry.Status);
    }

    [Fact]
    public void Running_service_is_not_expired_and_can_complete_after_the_window()
    {
        var entry = Create();
        entry.Call(JoinedAtUtc.AddMinutes(8));
        entry.StartService(JoinedAtUtc.AddMinutes(9));

        Assert.Throws<InvalidOperationException>(() => entry.Expire(JoinedAtUtc.AddMinutes(10)));
        Assert.Throws<InvalidOperationException>(() => entry.MarkNoShow(JoinedAtUtc.AddMinutes(10)));
        entry.Complete(JoinedAtUtc.AddMinutes(45));

        Assert.Equal(QueueEntryStatus.Completed, entry.Status);
        Assert.Equal(JoinedAtUtc.AddMinutes(45), entry.CompletedAtUtc);
        Assert.Null(entry.ExpiredAtUtc);
        Assert.Null(entry.NoShowAtUtc);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("call")]
    [InlineData("recall")]
    [InlineData("noShow")]
    [InlineData("return")]
    [InlineData("expire")]
    [InlineData("start")]
    [InlineData("complete")]
    public void Lifecycle_changes_cannot_move_backwards_in_time(string operation)
    {
        var entry = Prepare(operation);
        var originalStatus = entry.Status;
        var originalUpdatedAt = entry.UpdatedAt;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            Apply(entry, operation, JoinedAtUtc.AddTicks(-1)));

        Assert.Contains("chronologically", exception.Message);
        Assert.Equal(originalStatus, entry.Status);
        Assert.Equal(originalUpdatedAt, entry.UpdatedAt);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("call")]
    [InlineData("recall")]
    [InlineData("noShow")]
    [InlineData("return")]
    [InlineData("expire")]
    [InlineData("start")]
    [InlineData("complete")]
    public void Lifecycle_changes_require_an_explicit_utc_timestamp(string operation)
    {
        foreach (var kind in new[] { DateTimeKind.Unspecified, DateTimeKind.Local })
        {
            var entry = Prepare(operation);
            var originalStatus = entry.Status;
            var originalUpdatedAt = entry.UpdatedAt;

            Assert.Throws<ArgumentException>(() =>
                Apply(entry, operation, DateTime.SpecifyKind(JoinedAtUtc.AddMinutes(3), kind)));

            Assert.Equal(originalStatus, entry.Status);
            Assert.Equal(originalUpdatedAt, entry.UpdatedAt);
        }
    }

    [Theory]
    [InlineData(QueueEntryStatus.Waiting, "recall")]
    [InlineData(QueueEntryStatus.Waiting, "return")]
    [InlineData(QueueEntryStatus.Waiting, "noShow")]
    [InlineData(QueueEntryStatus.Waiting, "start")]
    [InlineData(QueueEntryStatus.Called, "call")]
    [InlineData(QueueEntryStatus.Called, "cancel")]
    [InlineData(QueueEntryStatus.Called, "complete")]
    [InlineData(QueueEntryStatus.Serving, "recall")]
    [InlineData(QueueEntryStatus.Serving, "return")]
    [InlineData(QueueEntryStatus.Serving, "cancel")]
    [InlineData(QueueEntryStatus.Serving, "start")]
    [InlineData(QueueEntryStatus.Completed, "expire")]
    [InlineData(QueueEntryStatus.Cancelled, "expire")]
    [InlineData(QueueEntryStatus.Expired, "recall")]
    [InlineData(QueueEntryStatus.NoShow, "expire")]
    public void Invalid_state_transitions_preserve_the_entry(QueueEntryStatus initialStatus, string operation)
    {
        var entry = Create();
        switch (initialStatus)
        {
            case QueueEntryStatus.Called:
                entry.Call(JoinedAtUtc.AddMinutes(1));
                break;
            case QueueEntryStatus.Serving:
            case QueueEntryStatus.Completed:
                entry.Call(JoinedAtUtc.AddMinutes(1));
                entry.StartService(JoinedAtUtc.AddMinutes(2));
                if (initialStatus == QueueEntryStatus.Completed)
                {
                    entry.Complete(JoinedAtUtc.AddMinutes(3));
                }
                break;
            case QueueEntryStatus.Cancelled:
                entry.Cancel(JoinedAtUtc.AddMinutes(1));
                break;
            case QueueEntryStatus.Expired:
                entry.Expire(JoinedAtUtc.AddMinutes(10));
                break;
            case QueueEntryStatus.NoShow:
                entry.Call(JoinedAtUtc.AddMinutes(1));
                entry.MarkNoShow(JoinedAtUtc.AddMinutes(2));
                break;
        }

        var originalUpdatedAt = entry.UpdatedAt;
        Assert.Throws<InvalidOperationException>(() =>
            Apply(entry, operation, JoinedAtUtc.AddMinutes(10)));
        Assert.Equal(initialStatus, entry.Status);
        Assert.Equal(originalUpdatedAt, entry.UpdatedAt);
    }

    [Fact]
    public void Closing_a_changed_window_expires_waiting_entries_before_the_original_deadline()
    {
        var entry = Create();
        entry.Expire(JoinedAtUtc.AddMinutes(2), windowClosed: true);
        Assert.Equal(QueueEntryStatus.Expired, entry.Status);
        Assert.Equal(JoinedAtUtc.AddMinutes(10), entry.WindowEndsAtUtc);
    }

    [Fact]
    public void Closing_a_changed_window_never_expires_a_running_service()
    {
        var entry = Create();
        entry.Call(JoinedAtUtc);
        entry.StartService(JoinedAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            entry.Expire(JoinedAtUtc.AddMinutes(2), windowClosed: true));
    }

    [Fact]
    public void Returning_uses_a_separate_ordering_timestamp_without_advancing_the_transition_clock()
    {
        var entry = Create();
        entry.Call(JoinedAtUtc);
        entry.ReturnToQueue(JoinedAtUtc, JoinedAtUtc.AddTicks(1));
        Assert.Equal(JoinedAtUtc.AddTicks(1), entry.WaitingSinceUtc);
        Assert.Equal(JoinedAtUtc, entry.UpdatedAt);
        entry.Call(JoinedAtUtc);
        Assert.Equal(QueueEntryStatus.Called, entry.Status);
    }

    private static QueueEntry Prepare(string operation)
    {
        var entry = Create();
        if (operation is "recall" or "noShow" or "return" or "start" or "complete")
        {
            entry.Call(JoinedAtUtc.AddMinutes(1));
        }

        if (operation == "complete")
        {
            entry.StartService(JoinedAtUtc.AddMinutes(2));
        }

        return entry;
    }

    private static void Apply(QueueEntry entry, string operation, DateTime timestampUtc)
    {
        switch (operation)
        {
            case "cancel": entry.Cancel(timestampUtc); break;
            case "call": entry.Call(timestampUtc); break;
            case "recall": entry.Recall(timestampUtc); break;
            case "noShow": entry.MarkNoShow(timestampUtc); break;
            case "return": entry.ReturnToQueue(timestampUtc); break;
            case "expire": entry.Expire(timestampUtc); break;
            case "start": entry.StartService(timestampUtc); break;
            case "complete": entry.Complete(timestampUtc); break;
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    private static QueueEntry Create(
        int queueNumber = 7,
        DateTime? joinedAtUtc = null,
        DateTime? windowEndsAtUtc = null) => QueueEntry.Create(
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        new DateOnly(2030, 1, 2),
        QueuePeriod.Daily,
        queueNumber,
        joinedAtUtc ?? JoinedAtUtc,
        windowEndsAtUtc ?? JoinedAtUtc.AddMinutes(10));

    private static QueueEntry CreateLegacy() => QueueEntry.Create(
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        new DateOnly(2030, 1, 2),
        QueuePeriod.Daily,
        7,
        JoinedAtUtc);
}
