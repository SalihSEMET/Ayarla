import type { AuthResponse } from '@/services/api/contracts';
import { appQueryClient } from '@/services/query/query-client';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';

import { authApi } from '../../api/auth-api';
import { getDeviceInstallationId } from '../../notifications/device-notifications';
import {
  clearRefreshToken,
  saveRefreshToken,
  takeRefreshTokenForSignOut,
} from '../session-secrets';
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
  getDeviceInstallationId: jest.fn(),
}));

jest.mock('../session-secrets', () => ({
  beginRefreshAttempt: jest.fn(),
  clearRefreshAttempt: jest.fn(),
  clearRefreshToken: jest.fn(),
  completeRefreshAttempt: jest.fn(),
  isRefreshAttemptCurrent: jest.fn(),
  loadRefreshToken: jest.fn(),
  saveRefreshToken: jest.fn(),
  takeRefreshTokenForSignOut: jest.fn(),
}));

const authApiMock = jest.mocked(authApi);
const clearRefreshTokenMock = jest.mocked(clearRefreshToken);
const getDeviceInstallationIdMock = jest.mocked(getDeviceInstallationId);
const saveRefreshTokenMock = jest.mocked(saveRefreshToken);
const takeRefreshTokenForSignOutMock = jest.mocked(
  takeRefreshTokenForSignOut,
);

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

function scope(authResponse: AuthResponse, sessionEpoch: number): SessionQueryScope {
  return {
    mode: authResponse.tenantId ? 'owner' : 'customer',
    sessionEpoch,
    tenantId: authResponse.tenantId,
    userId: authResponse.userId,
  };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((resolvePromise) => {
    resolve = resolvePromise;
  });
  return { promise, resolve };
}

async function waitFor(predicate: () => boolean, failureMessage: string) {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (predicate()) return;
    await new Promise<void>((resolve) => setImmediate(resolve));
  }
  throw new Error(failureMessage);
}

describe('session cache lifecycle', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    appQueryClient.clear();
    getDeviceInstallationIdMock.mockResolvedValue('installation-a');
    clearRefreshTokenMock.mockResolvedValue(undefined);
    saveRefreshTokenMock.mockResolvedValue(undefined);
    takeRefreshTokenForSignOutMock.mockResolvedValue({
      persistedCredentialRemoved: true,
      refreshToken: 'refresh-token',
    });
    authApiMock.revoke.mockResolvedValue(undefined);

    const userA = response();
    useSessionStore.setState({
      busy: false,
      error: null,
      mode: 'owner',
      session: session(userA),
      sessionEpoch: 5,
      status: 'authenticated',
    });
  });

  afterEach(() => {
    appQueryClient.clear();
  });

  it('cancels user A queries before logout and keeps them away from user B', async () => {
    const userA = response();
    const userAScope = scope(userA, 5);
    const oldRequest = deferred<readonly string[]>();
    let oldRequestWasAborted = false;
    const oldFetch = appQueryClient
      .fetchQuery({
        queryFn: async ({ signal }) => {
          signal.addEventListener('abort', () => {
            oldRequestWasAborted = true;
          });
          return oldRequest.promise;
        },
        queryKey: queryKeys.owner.appointments(userAScope),
      })
      .catch((error: unknown) => error);
    appQueryClient.setQueryData(
      queryKeys.public.business.detail('business-a'),
      { name: 'Public business' },
    );
    appQueryClient.setQueryData(
      queryKeys.device.notificationPermission,
      'granted',
    );

    await useSessionStore.getState().signOut();
    expect(oldRequestWasAborted).toBe(true);
    expect(useSessionStore.getState().status).toBe('anonymous');

    const userB = response({
      email: 'customer@example.com',
      roles: ['Customer'],
      tenantId: null,
      tenants: [],
      userId: 'user-b',
    });
    authApiMock.login.mockResolvedValue(userB);
    await useSessionStore.getState().login({
      email: 'customer@example.com',
      password: 'password',
    });
    const userBScope = scope(userB, 7);
    appQueryClient.setQueryData(
      queryKeys.customer.appointments(userBScope),
      ['user-b-appointment'],
    );
    oldRequest.resolve(['user-a-appointment']);
    await oldFetch;

    expect(
      appQueryClient.getQueryData(queryKeys.owner.appointments(userAScope)),
    ).toBeUndefined();
    expect(
      appQueryClient.getQueryData(
        queryKeys.customer.appointments(userBScope),
      ),
    ).toEqual(['user-b-appointment']);
    expect(
      appQueryClient.getQueryData(
        queryKeys.public.business.detail('business-a'),
      ),
    ).toEqual({ name: 'Public business' });
    expect(
      appQueryClient.getQueryData(queryKeys.device.notificationPermission),
    ).toBe('granted');
  });

  it('removes tenant A cache before publishing tenant B', async () => {
    const tenantAScope = scope(response(), 5);
    const tenantAKey = queryKeys.owner.stats.range(
      tenantAScope,
      '2030-01-01',
      '2030-01-31',
    );
    appQueryClient.setQueryData(tenantAKey, { revenue: 100 });
    let cachedValueWhenTenantBWasPublished: unknown = 'not-published';
    const unsubscribe = useSessionStore.subscribe((state) => {
      if (state.session?.tenantId === 'tenant-b') {
        cachedValueWhenTenantBWasPublished =
          appQueryClient.getQueryData(tenantAKey);
      }
    });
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
    unsubscribe();

    expect(cachedValueWhenTenantBWasPublished).toBeUndefined();
    expect(appQueryClient.getQueryData(tenantAKey)).toBeUndefined();
    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({ mode: 'owner', sessionEpoch: 6 }),
    );
  });

  it('cannot resurrect a signed-out session with a late tenant response', async () => {
    const tenantResponse = deferred<AuthResponse>();
    authApiMock.selectTenant.mockReturnValue(tenantResponse.promise);

    const selection = useSessionStore.getState().selectTenant('tenant-b');
    await useSessionStore.getState().signOut();
    tenantResponse.resolve(response({ tenantId: 'tenant-b' }));

    await expect(selection).rejects.toMatchObject({
      name: 'SessionOperationSupersededError',
    });
    expect(useSessionStore.getState().status).toBe('anonymous');
    expect(useSessionStore.getState().session).toBeNull();
    expect(saveRefreshTokenMock).not.toHaveBeenCalled();
  });

  it('publishes a credential before a later failed authentication can supersede it', async () => {
    const credentialWrite = deferred<void>();
    const laterFailure = new Error('tenant-c unavailable');
    const tenantB = response({
      accessToken: 'tenant-b-access-token',
      refreshToken: 'tenant-b-refresh-token',
      tenantId: 'tenant-b',
      tenants: [
        {
          roles: ['BusinessOwner'],
          tenantId: 'tenant-b',
          tenantName: 'Tenant B',
        },
      ],
    });
    saveRefreshTokenMock.mockReturnValueOnce(credentialWrite.promise);
    authApiMock.selectTenant
      .mockResolvedValueOnce(tenantB)
      .mockRejectedValueOnce(laterFailure);

    const firstSelection = useSessionStore.getState().selectTenant('tenant-b');
    await waitFor(
      () => saveRefreshTokenMock.mock.calls.length === 1,
      'The first credential write did not start.',
    );

    const laterSelection = useSessionStore.getState().selectTenant('tenant-c');
    const laterResult = expect(laterSelection).rejects.toBe(laterFailure);
    expect(authApiMock.selectTenant).toHaveBeenCalledTimes(1);

    credentialWrite.resolve();
    await expect(firstSelection).resolves.toBeUndefined();
    await laterResult;

    expect(authApiMock.selectTenant).toHaveBeenCalledTimes(2);
    expect(saveRefreshTokenMock).toHaveBeenCalledTimes(1);
    expect(saveRefreshTokenMock).toHaveBeenCalledWith('tenant-b-refresh-token');
    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        busy: false,
        error: 'tenant-c unavailable',
        session: expect.objectContaining({ tenantId: 'tenant-b' }),
        status: 'authenticated',
      }),
    );
  });

  it('finishes sign-out before a later failed authentication starts', async () => {
    const revoke = deferred<void>();
    const loginFailure = new Error('login unavailable');
    const userAScope = scope(response(), 5);
    const userAKey = queryKeys.owner.appointments(userAScope);
    appQueryClient.setQueryData(userAKey, ['user-a-appointment']);
    authApiMock.revoke.mockReturnValue(revoke.promise);
    authApiMock.login.mockRejectedValue(loginFailure);

    const signOut = useSessionStore.getState().signOut();
    await waitFor(
      () => authApiMock.revoke.mock.calls.length === 1,
      'The revoke request did not start.',
    );

    const login = useSessionStore.getState().login({
      email: 'customer@example.com',
      password: 'password',
    });
    const loginResult = expect(login).rejects.toBe(loginFailure);
    expect(authApiMock.login).not.toHaveBeenCalled();

    revoke.resolve();
    await expect(signOut).resolves.toBeUndefined();
    await loginResult;

    expect(authApiMock.login).toHaveBeenCalledTimes(1);
    expect(appQueryClient.getQueryData(userAKey)).toBeUndefined();
    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        busy: false,
        error: 'login unavailable',
        mode: null,
        session: null,
        status: 'anonymous',
      }),
    );
  });

  it('signs out locally even when installation lookup fails', async () => {
    getDeviceInstallationIdMock.mockRejectedValue(new Error('device unavailable'));

    await expect(useSessionStore.getState().signOut()).resolves.toBeUndefined();

    expect(useSessionStore.getState().status).toBe('anonymous');
    expect(authApiMock.revoke).toHaveBeenCalledWith('refresh-token', undefined);
  });

  it('keeps the session active when local erase and server revoke both fail', async () => {
    takeRefreshTokenForSignOutMock.mockResolvedValue({
      persistedCredentialRemoved: false,
      refreshToken: 'refresh-token',
    });
    authApiMock.revoke.mockRejectedValue(new Error('offline'));

    await expect(useSessionStore.getState().signOut()).rejects.toMatchObject({
      name: 'SignOutDurabilityError',
    });

    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        error:
          'Oturum bu cihazda güvenli biçimde kapatılamadı. Bağlantını kontrol edip tekrar dene.',
        status: 'authenticated',
      }),
    );
    expect(useSessionStore.getState().session).not.toBeNull();
    expect(clearRefreshTokenMock).not.toHaveBeenCalled();
  });

  it('finishes sign-out when server revoke secures a failed local erase', async () => {
    takeRefreshTokenForSignOutMock.mockResolvedValue({
      persistedCredentialRemoved: false,
      refreshToken: 'refresh-token',
    });

    await expect(useSessionStore.getState().signOut()).resolves.toBeUndefined();

    expect(authApiMock.revoke).toHaveBeenCalledWith(
      'refresh-token',
      'installation-a',
    );
    expect(clearRefreshTokenMock).toHaveBeenCalledTimes(1);
    expect(useSessionStore.getState().status).toBe('anonymous');
  });
});
