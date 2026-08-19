namespace Ayarla.Domain.Scheduling;

public readonly record struct BookingWindow(DateTime StartAtUtc, DateTime ReservedUntilUtc);
