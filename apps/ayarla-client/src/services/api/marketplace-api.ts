import { apiRequest } from './api-client';
import { apiConfig } from './api-config';
import { authenticatedRequest } from './authenticated-api';
import type { BusinessSearchRequest, PagedResult, PublicBusiness } from './contracts';

export type CatalogItem = { id: string; label: string };
export type MediaItem = { id: string; kind: string; employeeId: string | null; url: string };
export type MarketplaceProfile = { businessId: string; categoryId: string; description: string; phone: string | null; websiteUrl: string | null; instagramUrl: string | null; amenities: string[]; media: MediaItem[]; employees: { id: string; name: string; biography: string; services: { id: string; name: string; description: string }[] }[] };
export type WaitlistItem = { id: string; businessId: string; employeeId: string; serviceId: string; date: string; status: number; businessName: string; serviceName: string };
export type CustomerLibrary = { favorites: PublicBusiness[]; recent: PublicBusiness[]; searches: { id: string; name: string; filters: BusinessSearchRequest }[]; waitlist: WaitlistItem[] };
export const marketplaceApi = {
  catalog: (signal?: AbortSignal) => apiRequest<{ categories: CatalogItem[]; amenities: CatalogItem[] }>('/api/discovery/catalog', { signal }),
  profile: (signal?: AbortSignal) => authenticatedRequest<MarketplaceProfile>('/api/marketplace/profile', { signal }),
  updateProfile: (body: Omit<MarketplaceProfile, 'businessId' | 'media' | 'employees'>) => authenticatedRequest<void>('/api/marketplace/profile', { method: 'PUT', body }),
  biography: (id: string, biography: string) => authenticatedRequest<void>(`/api/marketplace/employees/${id}/biography`, { method: 'PUT', body: { biography } }),
  description: (id: string, description: string) => authenticatedRequest<void>(`/api/marketplace/services/${id}/description`, { method: 'PUT', body: { description } }),
  upload: (kind: string, employeeId: string | null, base64: string) => authenticatedRequest<MediaItem>('/api/marketplace/media', { method: 'POST', body: { kind, employeeId, base64 } }),
  removeMedia: (id: string) => authenticatedRequest<void>(`/api/marketplace/media/${id}`, { method: 'DELETE' }),
  library: (signal?: AbortSignal) => authenticatedRequest<CustomerLibrary>('/api/marketplace/library', { signal }),
  favorites: (request: BusinessSearchRequest, signal?: AbortSignal) =>
    authenticatedRequest<PagedResult<PublicBusiness>>('/api/marketplace/favorites', { query: request, signal }),
  favorite: (business: string, favorite: boolean) => authenticatedRequest<void>(`/api/marketplace/favorites/${business}`, { method: 'PUT', body: favorite }),
  viewed: (business: string) => authenticatedRequest<void>(`/api/marketplace/recent/${business}`, { method: 'PUT' }),
  saveSearch: (name: string, filters: BusinessSearchRequest) => authenticatedRequest('/api/marketplace/searches', { method: 'POST', body: { name, filters } }),
  deleteSearch: (id: string) => authenticatedRequest<void>(`/api/marketplace/searches/${id}`, { method: 'DELETE' }),
  waitlist: (body: { businessId: string; employeeId: string; serviceId: string; date: string }) => authenticatedRequest('/api/marketplace/waitlist', { method: 'POST', body }),
  cancelWaitlist: (id: string) => authenticatedRequest<void>(`/api/marketplace/waitlist/${id}`, { method: 'DELETE' }),
};
// Only our media bytes are fetched automatically; arbitrary legacy URLs are not embedded.
export const mediaUrl = (path: string | null | undefined) => path && /^\/api\/marketplace\/media\/[a-f\d-]{36}$/i.test(path) ? `${apiConfig.baseUrl}${path}` : undefined;
