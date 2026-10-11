using Ayarla.Application.Interfaces;

namespace Ayarla.WebAPI.Demo;

public sealed record DemoWorkspaceLease(Guid Id, int Slot, DateTime ExpiresAtUtc);

public sealed class DemoWorkspaceContext(DemoOptions options, IHttpContextAccessor http) : IDemoWorkspace
{
    public const string ItemKey = "Ayarla.ValidatedDemoWorkspace";
    private DemoWorkspaceLease? _assigned;
    private DemoWorkspaceLease? Lease => _assigned ?? http.HttpContext?.Items[ItemKey] as DemoWorkspaceLease;
    public bool Enabled => options.Enabled;
    public Guid? Id => Lease?.Id;
    public int? Slot => Lease?.Slot;
    public DateTime? ExpiresAtUtc => Lease?.ExpiresAtUtc;
    public void Assign(DemoWorkspaceLease lease)
    {
        if (_assigned is not null && _assigned.Id != lease.Id)
            throw new InvalidOperationException("A service scope cannot change demo workspace.");
        _assigned = lease;
    }
}
