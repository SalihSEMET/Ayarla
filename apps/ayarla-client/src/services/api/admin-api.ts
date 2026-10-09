import { authenticatedRequest } from './authenticated-api';
import type { CursorPage, PlatformBusiness, PlatformSummary } from './contracts';

export const adminApi = {
  getBusinessesPage: (cursor: string | undefined, search: string, signal?: AbortSignal) =>
    authenticatedRequest<CursorPage<PlatformBusiness>>('/api/v1/platform-admin/businesses/page', { query: { cursor, search, pageSize: 30 }, signal }),
  getSummary: (signal?: AbortSignal) =>
    authenticatedRequest<PlatformSummary>('/api/platform-admin/summary', { signal }),

  getBusinesses: (signal?: AbortSignal) =>
    authenticatedRequest<PlatformBusiness[]>('/api/platform-admin/businesses', {
      signal,
    }),
};
