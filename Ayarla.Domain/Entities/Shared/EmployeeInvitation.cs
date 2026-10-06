using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class EmployeeInvitation : BaseEntity
{
    public Guid TenantId { get; set; }
    public Guid InviterId { get; set; }
    public Guid RecipientId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public string Status { get; set; } = "Pending";
    public byte[] RowVersion { get; set; } = [];
}
