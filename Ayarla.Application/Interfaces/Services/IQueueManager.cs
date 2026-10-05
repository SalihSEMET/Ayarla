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
    Task<IReadOnlyList<StaffQueueEntryDto>> GetStaffEntriesAsync(
        Guid userId,
        DateOnly? localDate,
        bool isOwner);
    Task<StaffQueueEntryDto> CallNextAsync(Guid userId, Guid employeeServiceId, bool isOwner);
    Task<StaffQueueEntryDto> StartServiceAsync(Guid userId, Guid queueEntryId, bool isOwner);
    Task<StaffQueueEntryDto> CompleteServiceAsync(Guid userId, Guid queueEntryId, bool isOwner);
    Task<StaffQueueEntryDto> RecallAsync(Guid userId, Guid queueEntryId, bool isOwner);
    Task<StaffQueueEntryDto> MarkNoShowAsync(Guid userId, Guid queueEntryId, bool isOwner);
    Task<StaffQueueEntryDto> ReturnToQueueAsync(Guid userId, Guid queueEntryId, bool isOwner);
}
