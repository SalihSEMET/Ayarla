using Ayarla.Domain.Enums;

namespace Ayarla.Application.Models.Chat;

public sealed record ChatActor(
    Guid UserId,
    Guid? TenantId,
    IReadOnlyCollection<UserRole> Roles);
