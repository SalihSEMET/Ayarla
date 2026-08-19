namespace Ayarla.Domain.Scheduling;

public readonly record struct AppointmentSlot(
    DateTime StartAtUtc,
    DateTime EndAtUtc,
    DateTime ReservedUntilUtc);
