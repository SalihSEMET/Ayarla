import { authenticatedRequest } from './authenticated-api';
import type { PlatformBusiness, PlatformSummary } from './contracts';

export const adminApi = {
  getSummary: () =>
    authenticatedRequest<PlatformSummary>('/api/platform-admin/summary'),

  getBusinesses: () =>
    authenticatedRequest<PlatformBusiness[]>('/api/platform-admin/businesses'),
};
