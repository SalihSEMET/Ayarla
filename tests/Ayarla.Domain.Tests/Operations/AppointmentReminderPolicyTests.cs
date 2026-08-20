using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class AppointmentReminderPolicyTests
{
    [Fact]
    public void Reminder_follows_processing_delivery_state_machine()
    {
        var startAtUtc = new DateTime(2030, 1, 2, 8, 0, 0, DateTimeKind.Utc);
        var reminder = AppointmentReminder.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            AppointmentReminderType.OneDayBefore,
            startAtUtc.AddDays(-1),
            startAtUtc);

        reminder.AttachBackgroundJob("job-1", startAtUtc.AddDays(-1));
        Assert.True(reminder.BeginAttempt(startAtUtc.AddDays(-1)));
        reminder.MarkDelivered(startAtUtc.AddDays(-1).AddMinutes(1));

        Assert.Equal(ReminderDeliveryStatus.Delivered, reminder.Status);
        Assert.Equal(1, reminder.AttemptCount);
        Assert.False(reminder.BeginAttempt(startAtUtc));
    }

    [Fact]
    public void Reminder_requires_utc_due_time_before_appointment()
    {
        var startAtUtc = new DateTime(2030, 1, 2, 8, 0, 0, DateTimeKind.Utc);
        Assert.Throws<ArgumentException>(() => AppointmentReminder.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            AppointmentReminderType.TwoHoursBefore,
            startAtUtc,
            startAtUtc));
        Assert.Throws<ArgumentException>(() => AppointmentReminder.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            AppointmentReminderType.TwoHoursBefore,
            DateTime.SpecifyKind(startAtUtc.AddHours(-2), DateTimeKind.Local),
            startAtUtc));
    }
}
