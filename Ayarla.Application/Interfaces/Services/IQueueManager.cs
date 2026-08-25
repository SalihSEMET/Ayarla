using Ayarla.Application.DTOs.Queue;

namespace Ayarla.Application.Interfaces.Services;

public interface IQueueManager
{
    Task<QueuePolicyDto?> GetPolicyAsync(Guid userId, Guid employeeServiceId, bool isOwner);
    Task<QueuePolicyDto> ConfigurePolicyAsync(Guid userId, UpsertQueuePolicyDto request, bool isOwner);
    Task DisablePolicyAsync(Guid userId, Guid employeeServiceId, bool isOwner);
    Task<QueueAvailabilityDto> GetAvailabilityAsync(Guid businessId, Guid employeeServiceId);
    Task<QueueEntryDto> JoinAsync(Guid customerId, JoinQueueDto request);
    Task<IReadOnlyList<QueueEntryDto>> GetCustomerEntriesAsync(Guid customerId);
    Task CancelAsync(Guid customerId, Guid queueEntryId);
}
