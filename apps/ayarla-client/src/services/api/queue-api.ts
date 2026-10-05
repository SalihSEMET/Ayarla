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
  getAvailability: (
    businessId: string,
    employeeServiceId: string,
    signal?: AbortSignal,
  ) =>
    apiRequest<QueueAvailability>('/api/queue/availability', {
      query: { businessId, employeeServiceId },
      signal,
    }),

  join: (businessId: string, employeeServiceId: string) =>
    authenticatedRequest<QueueEntry>('/api/queue/entries', {
      body: { businessId, employeeServiceId },
      method: 'POST',
    }),

  getMine: (signal?: AbortSignal) =>
    authenticatedRequest<QueueEntry[]>('/api/queue/entries/mine', { signal }),

  cancel: (queueEntryId: string) =>
    authenticatedRequest<void>(`/api/queue/entries/${queueEntryId}/cancel`, {
      method: 'PUT',
    }),

  getPolicy: async (employeeServiceId: string, signal?: AbortSignal) =>
    (await authenticatedRequest<QueuePolicy | null | undefined>(
      `/api/queue/policy/${employeeServiceId}`,
      { signal },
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

  getStaffEntries: (date?: string, signal?: AbortSignal) =>
    authenticatedRequest<StaffQueueEntry[]>('/api/queue/staff/entries', {
      query: { date },
      signal,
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

  recall: (queueEntryId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/entries/${queueEntryId}/recall`,
      { method: 'PUT' },
    ),

  markNoShow: (queueEntryId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/entries/${queueEntryId}/no-show`,
      { method: 'PUT' },
    ),

  returnToQueue: (queueEntryId: string) =>
    authenticatedRequest<StaffQueueEntry>(
      `/api/queue/staff/entries/${queueEntryId}/return-to-queue`,
      { method: 'PUT' },
    ),
};
