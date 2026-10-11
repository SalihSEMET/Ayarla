using System.Collections.Concurrent;

namespace Ayarla.WebAPI.Realtime;

public sealed record AttendanceQrSubscription(Guid TenantId, Guid BusinessId, Guid? WorkspaceId = null);

public sealed class AttendanceQrSubscriptionRegistry
{
    private readonly ConcurrentDictionary<string, AttendanceQrSubscription> _connections = new();

    public void Add(string connectionId, AttendanceQrSubscription subscription) =>
        _connections[connectionId] = subscription;

    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    public IReadOnlyList<AttendanceQrSubscription> GetActiveSubscriptions() =>
        _connections.Values
            .Distinct()
            .ToArray();
}
