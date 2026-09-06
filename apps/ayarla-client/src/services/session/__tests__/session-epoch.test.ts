import type { AuthResponse } from '@/services/api/contracts';

import { authApi } from '../../api/auth-api';
import { clearSessionQueryBoundary } from '../../query/session-query-boundary';
import { saveRefreshToken } from '../session-secrets';
import { type Session, useSessionStore } from '../session-store';

jest.mock('../../api/auth-api', () => ({
  authApi: {
    login: jest.fn(),
    refresh: jest.fn(),
    registerBusiness: jest.fn(),
    registerCustomer: jest.fn(),
    revoke: jest.fn(),
    selectTenant: jest.fn(),
  },
}));

jest.mock('../../notifications/device-notifications', () => ({
  getDeviceInstallationId: jest.fn().mockResolvedValue(null),
}));

jest.mock('../../query/session-query-boundary', () => ({
  clearSessionQueryBoundary: jest.fn().mockResolvedValue(undefined),
}));

jest.mock('../session-secrets', () => ({
  beginRefreshAttempt: jest.fn().mockResolvedValue({
    refreshAttemptId: '019cba83-5d7a-7000-8000-000000000001',
    refreshToken: 'refresh-token',
  }),
  clearRefreshAttempt: jest.fn().mockResolvedValue(true),
  clearRefreshToken: jest.fn(),
  completeRefreshAttempt: jest.fn().mockResolvedValue(true),
  isRefreshAttemptCurrent: jest.fn().mockResolvedValue(true),
  loadRefreshToken: jest.fn(),
  saveRefreshToken: jest.fn(),
  takeRefreshTokenForSignOut: jest.fn(),
}));

const authApiMock = jest.mocked(authApi);
const clearSessionQueryBoundaryMock = jest.mocked(clearSessionQueryBoundary);
const saveRefreshTokenMock = jest.mocked(saveRefreshToken);

function response(overrides: Partial<AuthResponse> = {}): AuthResponse {
  return {
    accessToken: 'access-token',
    accessTokenExpiresAtUtc: '2030-01-01T00:15:00Z',
    email: 'owner@example.com',
    refreshToken: 'refresh-token',
    refreshTokenExpiresAtUtc: '2030-01-08T00:00:00Z',
    roles: ['BusinessOwner', 'Customer'],
    tenantId: 'tenant-a',
    tenants: [
      {
        roles: ['BusinessOwner'],
        tenantId: 'tenant-a',
        tenantName: 'Tenant A',
      },
    ],
    userId: 'user-a',
    ...overrides,
  };
}

function session(authResponse: AuthResponse): Session {
  return {
    accessToken: authResponse.accessToken,
    accessTokenExpiresAtUtc: authResponse.accessTokenExpiresAtUtc,
    email: authResponse.email,
    refreshTokenExpiresAtUtc: authResponse.refreshTokenExpiresAtUtc,
    roles: authResponse.roles,
    tenantId: authResponse.tenantId,
    tenants: authResponse.tenants,
    userId: authResponse.userId,
  };
}

describe('session query epoch lifecycle', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    clearSessionQueryBoundaryMock.mockResolvedValue(undefined);
    saveRefreshTokenMock.mockResolvedValue(undefined);
    const current = response();
    useSessionStore.setState({
      busy: false,
      error: null,
      mode: 'owner',
      session: session(current),
      sessionEpoch: 7,
      status: 'authenticated',
    });
  });

  it('preserves the epoch when refresh keeps the same access scope', async () => {
    authApiMock.refresh.mockResolvedValue(
      response({ accessToken: 'renewed-access-token' }),
    );

    await useSessionStore.getState().refresh();

    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        mode: 'owner',
        sessionEpoch: 7,
      }),
    );
    expect(clearSessionQueryBoundaryMock).not.toHaveBeenCalled();
  });

  it('increments the epoch when tenant selection changes the tenant', async () => {
    authApiMock.selectTenant.mockResolvedValue(
      response({
        tenantId: 'tenant-b',
        tenants: [
          {
            roles: ['BusinessOwner'],
            tenantId: 'tenant-b',
            tenantName: 'Tenant B',
          },
        ],
      }),
    );

    await useSessionStore.getState().selectTenant('tenant-b');

    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        mode: 'owner',
        sessionEpoch: 8,
      }),
    );
    expect(clearSessionQueryBoundaryMock).toHaveBeenCalledTimes(1);
  });

  it('increments the epoch when the active mode changes', async () => {
    await useSessionStore.getState().continueAsCustomer();

    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        mode: 'customer',
        sessionEpoch: 8,
      }),
    );
    expect(clearSessionQueryBoundaryMock).toHaveBeenCalledTimes(1);
  });
});
