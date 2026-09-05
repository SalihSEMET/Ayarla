import { authenticatedRequest } from './authenticated-api';
import type { PlatformBusiness, PlatformSummary } from './contracts';

export const adminApi = {
  getSummary: (signal?: AbortSignal) =>
    authenticatedRequest<PlatformSummary>('/api/platform-admin/summary', { signal }),

  getBusinesses: (signal?: AbortSignal) =>
    authenticatedRequest<PlatformBusiness[]>('/api/platform-admin/businesses', {
      signal,
    }),
};
