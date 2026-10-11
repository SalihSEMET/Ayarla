namespace Ayarla.Application.Interfaces;

// Assigned by the server after validating the visitor capability, never from a
// caller-supplied schema name. Normal installations leave this disabled.
public interface IDemoWorkspace
{
    bool Enabled { get; }
    Guid? Id { get; }
    int? Slot { get; }
    DateTime? ExpiresAtUtc { get; }
}
