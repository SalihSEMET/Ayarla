import { apiRequest } from './api-client';
import type {
  AddressOption,
  BusinessLocationVerification,
  VerifyBusinessLocationRequest,
} from './contracts';

export const locationApi = {
  getProvinces: (signal?: AbortSignal) => apiRequest<AddressOption[]>('/api/locations/provinces', { signal }),

  getDistricts: (provinceId: number, signal?: AbortSignal) =>
    apiRequest<AddressOption[]>(`/api/locations/provinces/${provinceId}/districts`, { signal }),

  getNeighborhoods: (districtId: number, signal?: AbortSignal) =>
    apiRequest<AddressOption[]>(`/api/locations/districts/${districtId}/neighborhoods`, { signal }),

  verifyBusiness: (request: VerifyBusinessLocationRequest, signal?: AbortSignal) =>
    apiRequest<BusinessLocationVerification>('/api/locations/verify-business', {
      body: request,
      method: 'POST',
      signal,
    }),
};
