import { randomUUID } from 'expo-crypto';

import { apiRequest } from './api-client';
import type {
  AuthResponse,
  LoginRequest,
  RegisterBusinessRequest,
  RegisterCustomerRequest,
} from './contracts';

export const authApi = {
  login: (request: LoginRequest) =>
    apiRequest<AuthResponse>('/api/auth/login', {
      body: request,
      method: 'POST',
    }),

  registerCustomer: (request: RegisterCustomerRequest) =>
    apiRequest<AuthResponse>('/api/auth/register', {
      body: request,
      method: 'POST',
    }),

  registerBusiness: (request: RegisterBusinessRequest) =>
    apiRequest<AuthResponse>('/api/business/register', {
      body: request,
      method: 'POST',
    }),

  refresh: (refreshToken: string, refreshAttemptId = randomUUID()) =>
    apiRequest<AuthResponse>('/api/auth/refresh', {
      body: { refreshAttemptId, refreshToken },
      method: 'POST',
    }),

  revoke: (refreshToken: string, deviceInstallationId?: string) =>
    apiRequest<void>('/api/auth/revoke', {
      body: { deviceInstallationId, refreshToken },
      method: 'POST',
    }),

  selectTenant: (accessToken: string, tenantId: string) =>
    apiRequest<AuthResponse>('/api/auth/select-tenant', {
      accessToken,
      body: { tenantId },
      method: 'POST',
    }),
};
