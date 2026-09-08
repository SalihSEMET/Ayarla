using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class AppointmentLifecycleTests
{
    private static readonly DateTime CreatedAtUtc =
        new(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime StartAtUtc =
        new(2030, 1, 2, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid CustomerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid EmployeeUserId =
        Guid.Parse("33333333-3333-3333-3333-333333333333");

    public static TheoryData<
        AppointmentStatus,
        AppointmentLifecycleAction,
        AppointmentStatus,
        AppointmentActorType,
        AppointmentStatusReason,
        string?> AllowedTransitions => new()
    {
        {
            AppointmentStatus.Pending,
            AppointmentLifecycleAction.Approve,
            AppointmentStatus.Approved,
            AppointmentActorType.BusinessOwner,
            AppointmentStatusReason.Approved,
            null
        },
        {
            AppointmentStatus.Pending,
            AppointmentLifecycleAction.Reject,
            AppointmentStatus.Canceled,
            AppointmentActorType.BusinessOwner,
            AppointmentStatusReason.RejectedByBusiness,
            "The requested time cannot be staffed."
        },
        {
            AppointmentStatus.Pending,
            AppointmentLifecycleAction.Cancel,
            AppointmentStatus.Canceled,
            AppointmentActorType.Customer,
            AppointmentStatusReason.CanceledByCustomer,
            "Plans changed."
        },
        {
            AppointmentStatus.Approved,
            AppointmentLifecycleAction.CheckIn,
            AppointmentStatus.CheckedIn,
            AppointmentActorType.Employee,
            AppointmentStatusReason.CheckedIn,
            null
        },
        {
            AppointmentStatus.Approved,
            AppointmentLifecycleAction.Cancel,
            AppointmentStatus.Canceled,
            AppointmentActorType.BusinessOwner,
            AppointmentStatusReason.CanceledByBusiness,
            "The business is unexpectedly closed."
        },
        {
            AppointmentStatus.Approved,
            AppointmentLifecycleAction.MarkNoShow,
            AppointmentStatus.NoShow,
            AppointmentActorType.Employee,
            AppointmentStatusReason.ManualNoShow,
            "Customer did not arrive."
        },
        {
            AppointmentStatus.CheckedIn,
            AppointmentLifecycleAction.StartService,
            AppointmentStatus.InProgress,
            AppointmentActorType.Employee,
            AppointmentStatusReason.ServiceStarted,
            null
        },
        {
            AppointmentStatus.CheckedIn,
            AppointmentLifecycleAction.Cancel,
            AppointmentStatus.Canceled,
            AppointmentActorType.BusinessOwner,
            AppointmentStatusReason.CanceledByBusiness,
            "Service cannot safely continue."
        },
        {
            AppointmentStatus.InProgress,
            AppointmentLifecycleAction.Complete,
            AppointmentStatus.Completed,
            AppointmentActorType.Employee,
            AppointmentStatusReason.ServiceCompleted,
            null
        }
    };

    public static IEnumerable<object[]> InvalidTransitions()
    {
        var allowed = AllowedTransitions
            .Select(row => ((AppointmentStatus)row[0], (AppointmentLifecycleAction)row[1]))
            .ToHashSet();

        foreach (var status in Enum.GetValues<AppointmentStatus>())
        {
            foreach (var action in Enum.GetValues<AppointmentLifecycleAction>())
            {
                if (!allowed.Contains((status, action)))
                {
                    yield return [status, action];
                }
            }
        }
    }

    [Fact]
    public void Persisted_status_values_remain_stable_and_new_values_are_appended()
    {
        Assert.Equal(1, (int)AppointmentStatus.Pending);
        Assert.Equal(2, (int)AppointmentStatus.Approved);
        Assert.Equal(3, (int)AppointmentStatus.Completed);
        Assert.Equal(4, (int)AppointmentStatus.Canceled);
        Assert.Equal(5, (int)AppointmentStatus.NoShow);
        Assert.Equal(6, (int)AppointmentStatus.CheckedIn);
        Assert.Equal(7, (int)AppointmentStatus.InProgress);
    }

    [Fact]
    public void Create_records_deterministic_pending_state_and_customer_history()
    {
        var approvalDeadlineAtUtc = StartAtUtc.AddHours(-2);

        var appointment = CreatePending(approvalDeadlineAtUtc);

        Assert.Equal(CreatedAtUtc, appointment.CreatedAt);
        Assert.Equal(approvalDeadlineAtUtc, appointment.ApprovalDeadlineAtUtc);
        Assert.Equal(CreatedAtUtc, appointment.StatusChangedAtUtc);
        Assert.Equal(AppointmentStatus.Pending, appointment.Status);
        Assert.Equal(AppointmentStatusReason.Created, appointment.StatusReason);
        Assert.Null(appointment.StatusReasonNote);
        Assert.True(appointment.BlocksAvailability);
        var history = Assert.Single(appointment.Histories);
        Assert.Equal(appointment.Id, history.AppointmentId);
        Assert.Null(history.FromStatus);
        Assert.Equal(AppointmentStatus.Pending, history.ToStatus);
        Assert.Equal(AppointmentActorType.Customer, history.ActorType);
        Assert.Equal(CustomerId, history.ActorUserId);
        Assert.Equal(AppointmentStatusReason.Created, history.Reason);
        Assert.Equal(CreatedAtUtc, history.ChangedAtUtc);
    }

    [Fact]
    public void Create_preserves_booking_idempotency_key_while_allowing_legacy_nulls()
    {
        var bookingRequestId = Guid.CreateVersion7();

        Assert.Null(CreatePending().BookingRequestId);
        Assert.Equal(
            bookingRequestId,
            CreatePending(bookingRequestId: bookingRequestId).BookingRequestId);
        Assert.Throws<ArgumentException>(() =>
            CreatePending(bookingRequestId: Guid.Empty));
    }

    [Fact]
    public void Create_requires_utc_and_an_approval_deadline_within_creation_and_start()
    {
        Assert.Throws<ArgumentException>(() => CreatePending(StartAtUtc.AddSeconds(1)));
        Assert.Throws<ArgumentException>(() => CreatePending(CreatedAtUtc.AddSeconds(-1)));
        Assert.Throws<ArgumentException>(() => Appointment.Create(
            Guid.CreateVersion7(),
            CustomerId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            StartAtUtc,
            StartAtUtc.AddMinutes(30),
            StartAtUtc.AddMinutes(40),
            100m,
            null,
            DateTime.SpecifyKind(CreatedAtUtc, DateTimeKind.Unspecified),
            StartAtUtc));
    }

    [Theory]
    [MemberData(nameof(AllowedTransitions))]
    public void Allowed_transition_graph_records_current_state_and_immutable_history(
        AppointmentStatus fromStatus,
        AppointmentLifecycleAction action,
        AppointmentStatus expectedStatus,
        AppointmentActorType actorType,
        AppointmentStatusReason reason,
        string? reasonNote)
    {
        var appointment = CreateInStatus(fromStatus);
        var previousHistoryCount = appointment.Histories.Count;
        var changedAtUtc = ResolveAllowedTransitionTime(action, appointment);
        var actorUserId = ResolveActorUserId(actorType);

        var history = appointment.TransitionTo(
            action,
            actorType,
            actorUserId,
            reason,
            reasonNote,
            changedAtUtc);

        Assert.Equal(expectedStatus, appointment.Status);
        Assert.Equal(reason, appointment.StatusReason);
        Assert.Equal(reasonNote?.Trim(), appointment.StatusReasonNote);
        Assert.Equal(changedAtUtc, appointment.StatusChangedAtUtc);
        Assert.Equal(changedAtUtc, appointment.UpdatedAt);
        Assert.Equal(previousHistoryCount + 1, appointment.Histories.Count);
        Assert.Same(history, appointment.Histories.Last());
        Assert.Equal(fromStatus, history.FromStatus);
        Assert.Equal(expectedStatus, history.ToStatus);
        Assert.Equal(actorType, history.ActorType);
        Assert.Equal(actorUserId, history.ActorUserId);
        Assert.Equal(reason, history.Reason);
        Assert.Equal(reasonNote?.Trim(), history.ReasonNote);
        Assert.Equal(changedAtUtc, history.ChangedAtUtc);
    }

    [Theory]
    [MemberData(nameof(InvalidTransitions))]
    public void Every_transition_outside_the_allowed_graph_is_rejected(
        AppointmentStatus status,
        AppointmentLifecycleAction action)
    {
        var appointment = CreateInStatus(status);
        var (actorType, actorUserId, reason, reasonNote) = ResolveActionInput(action);
        var originalHistoryCount = appointment.Histories.Count;

        Assert.Throws<InvalidOperationException>(() => appointment.TransitionTo(
            action,
            actorType,
            actorUserId,
            reason,
            reasonNote,
            StartAtUtc.AddHours(2)));
        Assert.Equal(status, appointment.Status);
        Assert.Equal(originalHistoryCount, appointment.Histories.Count);
    }

    [Theory]
    [InlineData(AppointmentStatusReason.RejectedByBusiness)]
    [InlineData(AppointmentStatusReason.CanceledByCustomer)]
    [InlineData(AppointmentStatusReason.CanceledByBusiness)]
    [InlineData(AppointmentStatusReason.ManualNoShow)]
    public void Human_decision_reasons_require_a_nonempty_note_of_at_most_500_characters(
        AppointmentStatusReason reason)
    {
        var (appointment, action, actorType, actorUserId, changedAtUtc) =
            CreateForReason(reason);

        Assert.Throws<ArgumentException>(() => appointment.TransitionTo(
            action,
            actorType,
            actorUserId,
            reason,
            "   ",
            changedAtUtc));
        Assert.Throws<ArgumentException>(() => appointment.TransitionTo(
            action,
            actorType,
            actorUserId,
            reason,
            new string('x', 501),
            changedAtUtc));
    }

    [Fact]
    public void Actor_shape_and_action_reason_pair_are_validated_before_mutation()
    {
        var systemWithUser = CreatePending();
        Assert.Throws<ArgumentException>(() => systemWithUser.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.System,
            OwnerId,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            CreatedAtUtc.AddHours(1)));

        var userWithoutId = CreatePending();
        Assert.Throws<ArgumentException>(() => userWithoutId.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            actorUserId: null,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            CreatedAtUtc.AddHours(1)));

        var wrongReason = CreatePending();
        Assert.Throws<ArgumentException>(() => wrongReason.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            OwnerId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            CreatedAtUtc.AddHours(1)));

        Assert.All(
            [systemWithUser, userWithoutId, wrongReason],
            appointment =>
            {
                Assert.Equal(AppointmentStatus.Pending, appointment.Status);
                Assert.Single(appointment.Histories);
            });
    }

    [Fact]
    public void Completion_cannot_precede_start_and_no_show_cannot_precede_end()
    {
        var inProgress = CreateInStatus(AppointmentStatus.InProgress);
        var historyCount = inProgress.Histories.Count;
        Assert.Throws<InvalidOperationException>(() => inProgress.TransitionTo(
            AppointmentLifecycleAction.Complete,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            StartAtUtc.AddTicks(-1)));
        Assert.Equal(AppointmentStatus.InProgress, inProgress.Status);
        Assert.Equal(historyCount, inProgress.Histories.Count);

        var approved = CreateInStatus(AppointmentStatus.Approved);
        historyCount = approved.Histories.Count;
        Assert.Throws<InvalidOperationException>(() => approved.TransitionTo(
            AppointmentLifecycleAction.MarkNoShow,
            AppointmentActorType.System,
            actorUserId: null,
            AppointmentStatusReason.AutomaticNoShow,
            reasonNote: null,
            approved.EndAtUtc.AddTicks(-1)));
        Assert.Equal(AppointmentStatus.Approved, approved.Status);
        Assert.Equal(historyCount, approved.Histories.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Check_in_at_or_after_end_is_rejected(int ticksAfterEnd)
    {
        var approved = CreateInStatus(AppointmentStatus.Approved);
        Assert.Throws<InvalidOperationException>(() => approved.TransitionTo(
            AppointmentLifecycleAction.CheckIn,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.CheckedIn,
            reasonNote: null,
            approved.EndAtUtc.AddTicks(ticksAfterEnd)));
        Assert.Equal(AppointmentStatus.Approved, approved.Status);
        Assert.Equal(2, approved.Histories.Count);
    }

    [Fact]
    public void Service_start_before_scheduled_start_is_rejected()
    {
        var checkedIn = CreateInStatus(AppointmentStatus.CheckedIn);
        var historyCount = checkedIn.Histories.Count;
        Assert.Throws<InvalidOperationException>(() => checkedIn.TransitionTo(
            AppointmentLifecycleAction.StartService,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceStarted,
            reasonNote: null,
            StartAtUtc.AddTicks(-1)));
        Assert.Equal(AppointmentStatus.CheckedIn, checkedIn.Status);
        Assert.Equal(historyCount, checkedIn.Histories.Count);
    }

    [Theory]
    [InlineData(AppointmentStatus.Pending, true)]
    [InlineData(AppointmentStatus.Approved, true)]
    [InlineData(AppointmentStatus.CheckedIn, true)]
    [InlineData(AppointmentStatus.InProgress, true)]
    [InlineData(AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Canceled, false)]
    [InlineData(AppointmentStatus.NoShow, false)]
    public void Availability_is_blocked_only_by_nonterminal_lifecycle_states(
        AppointmentStatus status,
        bool expected)
    {
        Assert.Equal(expected, CreateInStatus(status).BlocksAvailability);
    }

    [Fact]
    public void Server_action_policy_closes_pending_at_deadline_and_opens_no_show_at_grace_boundary()
    {
        var pending = CreatePending(StartAtUtc.AddHours(-2));
        Assert.Equal(
            [
                AppointmentLifecycleAction.Approve,
                AppointmentLifecycleAction.Reject,
                AppointmentLifecycleAction.Cancel
            ],
            pending.GetAllowedActions(
                pending.ApprovalDeadlineAtUtc.AddTicks(-1),
                TimeSpan.FromMinutes(15)));
        Assert.Empty(pending.GetAllowedActions(
            pending.ApprovalDeadlineAtUtc,
            TimeSpan.FromMinutes(15)));

        var approved = CreateInStatus(AppointmentStatus.Approved);
        Assert.Equal(
            [AppointmentLifecycleAction.CheckIn, AppointmentLifecycleAction.Cancel],
            approved.GetAllowedActions(
                approved.EndAtUtc.AddTicks(-1),
                TimeSpan.FromMinutes(15)));
        Assert.DoesNotContain(
            AppointmentLifecycleAction.MarkNoShow,
            approved.GetAllowedActions(
                approved.EndAtUtc.AddMinutes(15).AddTicks(-1),
                TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.Cancel],
            approved.GetAllowedActions(
                approved.EndAtUtc,
                TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.Cancel],
            approved.GetAllowedActions(
                approved.EndAtUtc.AddMinutes(15).AddTicks(-1),
                TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.MarkNoShow],
            approved.GetAllowedActions(
                approved.EndAtUtc.AddMinutes(15),
                TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.MarkNoShow],
            approved.GetAllowedActions(
                approved.EndAtUtc.AddHours(1),
                TimeSpan.FromMinutes(15)));

        var checkedIn = CreateInStatus(AppointmentStatus.CheckedIn);
        Assert.Equal(
            [AppointmentLifecycleAction.Cancel],
            checkedIn.GetAllowedActions(
                StartAtUtc.AddTicks(-1),
                TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.StartService, AppointmentLifecycleAction.Cancel],
            checkedIn.GetAllowedActions(StartAtUtc, TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public void Server_action_policy_hides_completion_before_start()
    {
        var inProgress = CreateInStatus(AppointmentStatus.InProgress);

        Assert.Empty(inProgress.GetAllowedActions(
            StartAtUtc.AddTicks(-1),
            TimeSpan.FromMinutes(15)));
        Assert.Equal(
            [AppointmentLifecycleAction.Complete],
            inProgress.GetAllowedActions(StartAtUtc, TimeSpan.FromMinutes(15)));
    }

    private static Appointment CreatePending(
        DateTime? approvalDeadlineAtUtc = null,
        Guid? bookingRequestId = null) =>
        Appointment.Create(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            CustomerId,
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            StartAtUtc,
            StartAtUtc.AddMinutes(30),
            StartAtUtc.AddMinutes(40),
            500m,
            "  Window seat  ",
            CreatedAtUtc,
            approvalDeadlineAtUtc ?? StartAtUtc.AddHours(-2),
            bookingRequestId);

    private static Appointment CreateInStatus(AppointmentStatus status)
    {
        var appointment = CreatePending();
        if (status == AppointmentStatus.Pending)
        {
            return appointment;
        }

        if (status == AppointmentStatus.Canceled)
        {
            appointment.TransitionTo(
                AppointmentLifecycleAction.Cancel,
                AppointmentActorType.Customer,
                CustomerId,
                AppointmentStatusReason.CanceledByCustomer,
                "Plans changed.",
                CreatedAtUtc.AddHours(1));
            return appointment;
        }

        appointment.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            OwnerId,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            CreatedAtUtc.AddHours(1));
        if (status == AppointmentStatus.Approved)
        {
            return appointment;
        }

        if (status == AppointmentStatus.NoShow)
        {
            appointment.TransitionTo(
                AppointmentLifecycleAction.MarkNoShow,
                AppointmentActorType.System,
                actorUserId: null,
                AppointmentStatusReason.AutomaticNoShow,
                reasonNote: null,
                appointment.EndAtUtc);
            return appointment;
        }

        appointment.TransitionTo(
            AppointmentLifecycleAction.CheckIn,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.CheckedIn,
            reasonNote: null,
            StartAtUtc.AddMinutes(-5));
        if (status == AppointmentStatus.CheckedIn)
        {
            return appointment;
        }

        appointment.TransitionTo(
            AppointmentLifecycleAction.StartService,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceStarted,
            reasonNote: null,
            StartAtUtc);
        if (status == AppointmentStatus.InProgress)
        {
            return appointment;
        }

        appointment.TransitionTo(
            AppointmentLifecycleAction.Complete,
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            appointment.EndAtUtc);
        return appointment;
    }

    private static Guid? ResolveActorUserId(AppointmentActorType actorType) => actorType switch
    {
        AppointmentActorType.System => null,
        AppointmentActorType.Customer => CustomerId,
        AppointmentActorType.BusinessOwner => OwnerId,
        AppointmentActorType.Employee => EmployeeUserId,
        _ => throw new ArgumentOutOfRangeException(nameof(actorType))
    };

    private static DateTime ResolveAllowedTransitionTime(
        AppointmentLifecycleAction action,
        Appointment appointment) => action switch
    {
        AppointmentLifecycleAction.CheckIn => appointment.StartAtUtc,
        AppointmentLifecycleAction.StartService => appointment.StartAtUtc,
        AppointmentLifecycleAction.MarkNoShow => appointment.EndAtUtc,
        _ => StartAtUtc.AddHours(2)
    };

    private static (
        AppointmentActorType ActorType,
        Guid? ActorUserId,
        AppointmentStatusReason Reason,
        string? ReasonNote) ResolveActionInput(AppointmentLifecycleAction action) => action switch
    {
        AppointmentLifecycleAction.Approve => (
            AppointmentActorType.BusinessOwner,
            OwnerId,
            AppointmentStatusReason.Approved,
            null),
        AppointmentLifecycleAction.Reject => (
            AppointmentActorType.BusinessOwner,
            OwnerId,
            AppointmentStatusReason.RejectedByBusiness,
            "Rejected."),
        AppointmentLifecycleAction.CheckIn => (
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.CheckedIn,
            null),
        AppointmentLifecycleAction.StartService => (
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceStarted,
            null),
        AppointmentLifecycleAction.Complete => (
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            null),
        AppointmentLifecycleAction.Cancel => (
            AppointmentActorType.BusinessOwner,
            OwnerId,
            AppointmentStatusReason.CanceledByBusiness,
            "Canceled."),
        AppointmentLifecycleAction.MarkNoShow => (
            AppointmentActorType.Employee,
            EmployeeUserId,
            AppointmentStatusReason.ManualNoShow,
            "No show."),
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private static (
        Appointment Appointment,
        AppointmentLifecycleAction Action,
        AppointmentActorType ActorType,
        Guid ActorUserId,
        DateTime ChangedAtUtc) CreateForReason(AppointmentStatusReason reason) => reason switch
    {
        AppointmentStatusReason.RejectedByBusiness => (
            CreateInStatus(AppointmentStatus.Pending),
            AppointmentLifecycleAction.Reject,
            AppointmentActorType.BusinessOwner,
            OwnerId,
            CreatedAtUtc.AddHours(2)),
        AppointmentStatusReason.CanceledByCustomer => (
            CreateInStatus(AppointmentStatus.Pending),
            AppointmentLifecycleAction.Cancel,
            AppointmentActorType.Customer,
            CustomerId,
            CreatedAtUtc.AddHours(2)),
        AppointmentStatusReason.CanceledByBusiness => (
            CreateInStatus(AppointmentStatus.Approved),
            AppointmentLifecycleAction.Cancel,
            AppointmentActorType.BusinessOwner,
            OwnerId,
            CreatedAtUtc.AddHours(2)),
        AppointmentStatusReason.ManualNoShow => (
            CreateInStatus(AppointmentStatus.Approved),
            AppointmentLifecycleAction.MarkNoShow,
            AppointmentActorType.Employee,
            EmployeeUserId,
            StartAtUtc.AddMinutes(30)),
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };
}
