import { apiRequest } from './api-client';
import type {
  AddressOption,
  BusinessLocationVerification,
  VerifyBusinessLocationRequest,
} from './contracts';

export const locationApi = {
  getProvinces: () => apiRequest<AddressOption[]>('/api/locations/provinces'),

  getDistricts: (provinceId: number) =>
    apiRequest<AddressOption[]>(`/api/locations/provinces/${provinceId}/districts`),

  getNeighborhoods: (districtId: number) =>
    apiRequest<AddressOption[]>(`/api/locations/districts/${districtId}/neighborhoods`),

  verifyBusiness: (request: VerifyBusinessLocationRequest, signal?: AbortSignal) =>
    apiRequest<BusinessLocationVerification>('/api/locations/verify-business', {
      body: request,
      method: 'POST',
      signal,
    }),
};
