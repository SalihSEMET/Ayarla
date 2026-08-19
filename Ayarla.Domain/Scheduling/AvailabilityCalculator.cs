namespace Ayarla.Domain.Scheduling;

public static class AvailabilityCalculator
{
    public static IReadOnlyList<AppointmentSlot> Calculate(
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        int durationInMinutes,
        int bufferInMinutes,
        IReadOnlyCollection<BookingWindow> existingBookings,
        int slotStepInMinutes = 15)
    {
        Validate(windowStartUtc, windowEndUtc, durationInMinutes, bufferInMinutes, slotStepInMinutes);

        var slots = new List<AppointmentSlot>();
        var duration = TimeSpan.FromMinutes(durationInMinutes);
        var reservationLength = duration + TimeSpan.FromMinutes(bufferInMinutes);
        var step = TimeSpan.FromMinutes(slotStepInMinutes);

        for (var startAtUtc = windowStartUtc;
             startAtUtc.Add(reservationLength) <= windowEndUtc;
             startAtUtc = startAtUtc.Add(step))
        {
            var reservedUntilUtc = startAtUtc.Add(reservationLength);
            var overlaps = existingBookings.Any(existing =>
                startAtUtc < existing.ReservedUntilUtc &&
                reservedUntilUtc > existing.StartAtUtc);
            if (!overlaps)
            {
                slots.Add(new AppointmentSlot(
                    startAtUtc,
                    startAtUtc.Add(duration),
                    reservedUntilUtc));
            }
        }

        return slots;
    }

    private static void Validate(
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        int durationInMinutes,
        int bufferInMinutes,
        int slotStepInMinutes)
    {
        if (windowStartUtc.Kind != DateTimeKind.Utc || windowEndUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Availability windows must use UTC.");
        }

        if (windowEndUtc <= windowStartUtc)
        {
            throw new ArgumentException("Availability window end must be after its start.");
        }

        if (durationInMinutes is < 5 or > 1440)
        {
            throw new ArgumentOutOfRangeException(nameof(durationInMinutes));
        }

        if (bufferInMinutes is < 0 or > 240)
        {
            throw new ArgumentOutOfRangeException(nameof(bufferInMinutes));
        }

        if (slotStepInMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(slotStepInMinutes));
        }
    }
}
