import { apiRequest } from './api-client';
import { authenticatedRequest } from './authenticated-api';
import type {
  QueueAvailability,
  QueueEntry,
  QueuePolicy,
  StaffQueueEntry,
  UpsertQueuePolicyRequest,
} from './contracts';

export const queueApi = {
  getAvailability: (businessId: string, employeeServiceId: string) =>
    apiRequest<QueueAvailability>('/api/queue/availability', {
      query: { businessId, employeeServiceId },
    }),

  join: (businessId: string, employeeServiceId: string) =>
    authenticatedRequest<QueueEntry>('/api/queue/entries', {
      body: { businessId, employeeServiceId },
      method: 'POST',
    }),

  getMine: () => authenticatedRequest<QueueEntry[]>('/api/queue/entries/mine'),

  cancel: (queueEntryId: string) =>
    authenticatedRequest<void>(`/api/queue/entries/${queueEntryId}/cancel`, {
      method: 'PUT',
    }),

  getPolicy: async (employeeServiceId: string) =>
    (await authenticatedRequest<QueuePolicy | null | undefined>(
      `/api/queue/policy/${employeeServiceId}`,
    )) ?? null,

  configurePolicy: (request: UpsertQueuePolicyRequest) =>
    authenticatedRequest<QueuePolicy>('/api/queue/policy', {
      body: request,
      method: 'PUT',
    }),

  disablePolicy: (employeeServiceId: string) =>
    authenticatedRequest<void>(`/api/queue/policy/${employeeServiceId}`, {
      method: 'DELETE',
    }),

  getStaffEntries: (date?: string) =>
    authenticatedRequest<StaffQueueEntry[]>('/api/queue/staff/entries', {
      query: { date },
    }),

  callNext: (employeeServiceId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/services/${employeeServiceId}/call-next`,
      { method: 'POST' },
    ),

  startService: (queueEntryId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/entries/${queueEntryId}/start`,
      { method: 'PUT' },
    ),

  completeService: (queueEntryId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/entries/${queueEntryId}/complete`,
      { method: 'PUT' },
    ),
};
