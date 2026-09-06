import { randomUUID } from 'expo-crypto';

import { apiRequest, ApiError } from '../../api/api-client';
import { authApi } from '../../api/auth-api';
import { authenticatedRequest } from '../../api/authenticated-api';
import type { AuthResponse } from '../../api/contracts';
import { getRealtimeAccessToken } from '../../realtime/realtime-auth';
import { coordinateSessionRefresh } from '../refresh-coordinator';
import {
  beginRefreshAttempt,
  clearRefreshToken,
  loadRefreshToken,
  saveRefreshToken,
} from '../session-secrets';
import { type Session, useSessionStore } from '../session-store';

jest.mock('expo-crypto', () => ({
  randomUUID: jest.fn(),
}));

jest.mock('../../api/api-client', () => {
  const actual = jest.requireActual('../../api/api-client');
  return { ...actual, apiRequest: jest.fn() };
});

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

const apiRequestMock = jest.mocked(apiRequest);
const authApiMock = jest.mocked(authApi);
const randomUUIDMock = jest.mocked(randomUUID);

function response(overrides: Partial<AuthResponse> = {}): AuthResponse {
  return {
    accessToken: 'renewed-access-token',
    accessTokenExpiresAtUtc: '2030-01-01T00:15:00Z',
    email: 'owner@example.com',
    refreshToken: 'rotated-refresh-token',
    refreshTokenExpiresAtUtc: '2030-01-08T00:00:00Z',
    roles: ['BusinessOwner'],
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

function session(authResponse = response()): Session {
  return {
    accessToken: 'expired-access-token',
    accessTokenExpiresAtUtc: '2020-01-01T00:00:00Z',
    email: authResponse.email,
    refreshTokenExpiresAtUtc: authResponse.refreshTokenExpiresAtUtc,
    roles: authResponse.roles,
    tenantId: authResponse.tenantId,
    tenants: authResponse.tenants,
    userId: authResponse.userId,
  };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((resolvePromise, rejectPromise) => {
    resolve = resolvePromise;
    reject = rejectPromise;
  });
  return { promise, reject, resolve };
}

async function waitForRefreshCall() {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (authApiMock.refresh.mock.calls.length > 0) return;
    await Promise.resolve();
  }
  throw new Error('Refresh call did not start.');
}

async function waitForApiCalls(expectedCalls: number) {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (apiRequestMock.mock.calls.length >= expectedCalls) return;
    await new Promise<void>((resolve) => setImmediate(resolve));
  }
  throw new Error(`API call ${expectedCalls} did not start.`);
}

async function waitForTenantSelectionCall() {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (authApiMock.selectTenant.mock.calls.length > 0) return;
    await Promise.resolve();
  }
  throw new Error('Tenant selection did not start.');
}

async function waitForRevokeCall() {
  for (let attempt = 0; attempt < 20; attempt++) {
    if (authApiMock.revoke.mock.calls.length > 0) return;
    await Promise.resolve();
  }
  throw new Error('Revoke call did not start.');
}

async function switchToNewSessionBoundary() {
  await saveRefreshToken('user-b-refresh-token');
  useSessionStore.setState({
    mode: 'customer',
    session: session(
      response({
        email: 'customer@example.com',
        roles: ['Customer'],
        tenantId: null,
        tenants: [],
        userId: 'user-b',
      }),
    ),
    sessionEpoch: 8,
    status: 'authenticated',
  });
}

describe('shared refresh coordinator', () => {
  beforeEach(async () => {
    jest.clearAllMocks();
    randomUUIDMock.mockReturnValue('019cba83-5d7a-7000-8000-000000000001');
    authApiMock.revoke.mockResolvedValue(undefined);
    await clearRefreshToken();
    await saveRefreshToken('refresh-token');
    useSessionStore.setState({
      busy: false,
      error: null,
      mode: 'owner',
      session: session(),
      sessionEpoch: 7,
      status: 'authenticated',
    });
  });

  afterEach(() => {
    jest.useRealTimers();
  });

  it('shares one refresh between a REST 401 and SignalR token request', async () => {
    const refreshResponse = deferred<AuthResponse>();
    authApiMock.refresh.mockReturnValue(refreshResponse.promise);
    apiRequestMock
      .mockRejectedValueOnce(new ApiError(401, 'expired'))
      .mockResolvedValueOnce({ ok: true } as never);

    const restRequest = authenticatedRequest<{ ok: boolean }>('/api/private');
    await waitForRefreshCall();
    const realtimeToken = getRealtimeAccessToken();

    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
    refreshResponse.resolve(response());

    await expect(Promise.all([restRequest, realtimeToken])).resolves.toEqual([
      { ok: true },
      'renewed-access-token',
    ]);
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
  });

  it('publishes through the newest boundary when a later caller joins', async () => {
    const refreshResponse = deferred<AuthResponse>();
    const tenantResponse = deferred<AuthResponse>();
    authApiMock.refresh.mockReturnValue(refreshResponse.promise);
    authApiMock.selectTenant.mockReturnValue(tenantResponse.promise);

    const firstRefresh = useSessionStore.getState().refresh();
    await waitForRefreshCall();
    const selection = useSessionStore.getState().selectTenant('tenant-b');
    await waitForTenantSelectionCall();
    const joinedRefresh = useSessionStore.getState().refresh();

    const firstResult = expect(firstRefresh).rejects.toMatchObject({
      name: 'SessionOperationSupersededError',
    });
    const joinedResult = expect(joinedRefresh).resolves.toBeUndefined();
    refreshResponse.resolve(response());
    await firstResult;
    await joinedResult;
    expect(useSessionStore.getState().session?.accessToken).toBe(
      'renewed-access-token',
    );
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);

    tenantResponse.resolve(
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
    await selection;
    expect(useSessionStore.getState().session?.tenantId).toBe('tenant-b');
  });

  it('publishes success to a caller joining in the completion microtask gap', async () => {
    const callbackStarted = deferred<void>();
    const callbackCompletion = deferred<void>();
    const joinedCreated = deferred<void>();
    const refreshed = response();
    const firstCallback = jest.fn(() => {
      callbackStarted.resolve(undefined);
      return callbackCompletion.promise;
    });
    const latestCallback = jest.fn();
    authApiMock.refresh.mockResolvedValue(refreshed);

    const firstRefresh = coordinateSessionRefresh({
      onInvalidCredentials: jest.fn(),
      onRefreshSucceeded: firstCallback,
    });
    await callbackStarted.promise;

    let joinedRefresh!: Promise<void>;
    callbackCompletion.resolve(undefined);
    queueMicrotask(() => {
      joinedRefresh = coordinateSessionRefresh({
        onInvalidCredentials: jest.fn(),
        onRefreshSucceeded: latestCallback,
      });
      joinedCreated.resolve(undefined);
    });
    await joinedCreated.promise;

    await expect(firstRefresh).resolves.toBeUndefined();
    await expect(joinedRefresh).resolves.toBeUndefined();

    expect(firstCallback).toHaveBeenCalledTimes(1);
    expect(latestCallback).toHaveBeenCalledTimes(1);
    expect(latestCallback).toHaveBeenCalledWith(refreshed);
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
  });

  it('publishes invalid credentials to a caller joining in the completion microtask gap', async () => {
    const callbackStarted = deferred<void>();
    const callbackCompletion = deferred<void>();
    const joinedCreated = deferred<void>();
    const invalidCredentials = new ApiError(401, 'invalid refresh token');
    const firstCallback = jest.fn(() => {
      callbackStarted.resolve(undefined);
      return callbackCompletion.promise;
    });
    const latestCallback = jest.fn();
    authApiMock.refresh.mockRejectedValue(invalidCredentials);

    const firstRefresh = coordinateSessionRefresh({
      onInvalidCredentials: firstCallback,
      onRefreshSucceeded: jest.fn(),
    });
    await callbackStarted.promise;

    const firstResult = expect(firstRefresh).rejects.toBe(invalidCredentials);
    let joinedRefresh!: Promise<void>;
    callbackCompletion.reject(new Error('stale publication rejected'));
    queueMicrotask(() => {
      joinedRefresh = coordinateSessionRefresh({
        onInvalidCredentials: latestCallback,
        onRefreshSucceeded: jest.fn(),
      });
      joinedCreated.resolve(undefined);
    });
    await joinedCreated.promise;

    await firstResult;
    await expect(joinedRefresh).rejects.toBe(invalidCredentials);

    expect(firstCallback).toHaveBeenCalledTimes(1);
    expect(latestCallback).toHaveBeenCalledTimes(1);
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
  });

  it('does not replay a late REST 401 inside a newer session boundary', async () => {
    const firstResponse = deferred<{ ok: boolean }>();
    apiRequestMock.mockReturnValueOnce(firstResponse.promise);
    const request = authenticatedRequest<{ ok: boolean }>('/api/private');
    const result = expect(request).rejects.toMatchObject({ status: 401 });

    await switchToNewSessionBoundary();
    firstResponse.reject(new ApiError(401, 'old session expired'));

    await result;
    expect(apiRequestMock).toHaveBeenCalledTimes(1);
    expect(authApiMock.refresh).not.toHaveBeenCalled();
  });

  it('rejects a successful response that resolves after the session changes', async () => {
    const firstResponse = deferred<{ ok: boolean }>();
    apiRequestMock.mockReturnValueOnce(firstResponse.promise);
    const request = authenticatedRequest<{ ok: boolean }>('/api/private');
    const result = expect(request).rejects.toMatchObject({ status: 401 });

    await switchToNewSessionBoundary();
    firstResponse.resolve({ ok: true });

    await result;
    expect(apiRequestMock).toHaveBeenCalledTimes(1);
    expect(authApiMock.refresh).not.toHaveBeenCalled();
  });

  it('rejects a retried success that resolves after the session changes', async () => {
    const retriedResponse = deferred<{ ok: boolean }>();
    apiRequestMock
      .mockRejectedValueOnce(new ApiError(401, 'expired'))
      .mockReturnValueOnce(retriedResponse.promise);
    authApiMock.refresh.mockResolvedValue(response());
    const request = authenticatedRequest<{ ok: boolean }>('/api/private');
    const result = expect(request).rejects.toMatchObject({ status: 401 });
    await waitForApiCalls(2);

    await switchToNewSessionBoundary();
    retriedResponse.resolve({ ok: true });

    await result;
    expect(apiRequestMock).toHaveBeenCalledTimes(2);
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
  });

  it('retries a lost response with the same persisted attempt ID', async () => {
    jest.useFakeTimers();
    authApiMock.refresh
      .mockRejectedValueOnce(new ApiError(0, 'response lost'))
      .mockResolvedValueOnce(response());

    const refresh = useSessionStore.getState().refresh();
    const result = expect(refresh).resolves.toBeUndefined();
    await waitForRefreshCall();
    await jest.advanceTimersByTimeAsync(250);
    await result;

    expect(authApiMock.refresh).toHaveBeenCalledTimes(2);
    expect(authApiMock.refresh.mock.calls[0]?.[1]).toBe(
      authApiMock.refresh.mock.calls[1]?.[1],
    );
    expect(randomUUIDMock).toHaveBeenCalledTimes(1);
    await expect(loadRefreshToken()).resolves.toBe('rotated-refresh-token');
  });

  it.each([0, 408, 409, 429, 500])(
    'preserves the session and attempt after transient status %s is exhausted',
    async (status) => {
      jest.useFakeTimers();
      const error = new ApiError(status, 'transient');
      authApiMock.refresh.mockRejectedValue(error);

      const refresh = useSessionStore.getState().refresh();
      const result = expect(refresh).rejects.toBe(error);
      await jest.runAllTimersAsync();
      await result;

      expect(useSessionStore.getState().status).toBe('authenticated');
      await expect(loadRefreshToken()).resolves.toBe('refresh-token');
      await expect(beginRefreshAttempt()).resolves.toEqual({
        refreshAttemptId: '019cba83-5d7a-7000-8000-000000000001',
        refreshToken: 'refresh-token',
      });
      expect(authApiMock.refresh).toHaveBeenCalledTimes(3);
    },
  );

  it.each([400, 401])(
    'clears credentials only after definite invalid status %s',
    async (status) => {
      const error = new ApiError(status, 'invalid refresh token');
      authApiMock.refresh.mockRejectedValue(error);

      await expect(useSessionStore.getState().refresh()).rejects.toBe(error);

      expect(useSessionStore.getState().status).toBe('anonymous');
      expect(useSessionStore.getState().session).toBeNull();
      await expect(loadRefreshToken()).resolves.toBeNull();
    },
  );

  it('rejects late refresh while sign-out revokes a completed shared rotation', async () => {
    const publicationStarted = deferred<void>();
    const publicationCompletion = deferred<void>();
    const revokeCompletion = deferred<void>();
    const refreshed = response();
    authApiMock.refresh.mockResolvedValue(refreshed);

    const heldPublication = coordinateSessionRefresh({
      onInvalidCredentials: jest.fn(),
      onRefreshSucceeded: () => {
        publicationStarted.resolve(undefined);
        return publicationCompletion.promise;
      },
    });
    await publicationStarted.promise;
    await expect(loadRefreshToken()).resolves.toBe('rotated-refresh-token');

    authApiMock.revoke.mockReturnValue(revokeCompletion.promise);
    const signOut = useSessionStore.getState().signOut();
    await waitForRevokeCall();
    expect(authApiMock.revoke).toHaveBeenCalledWith(
      'rotated-refresh-token',
      undefined,
    );

    const lateRefresh = useSessionStore.getState().refresh();
    const lateRefreshResult = expect(lateRefresh).rejects.toMatchObject({
      name: 'RefreshSupersededError',
    });
    const joinedSignOut = useSessionStore.getState().signOut();
    const signOutWasShared = joinedSignOut === signOut;

    publicationCompletion.resolve(undefined);
    await expect(heldPublication).resolves.toBeUndefined();
    revokeCompletion.resolve(undefined);
    await expect(signOut).resolves.toBeUndefined();
    await lateRefreshResult;
    await expect(joinedSignOut).resolves.toBeUndefined();

    expect(signOutWasShared).toBe(true);
    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
    expect(authApiMock.revoke).toHaveBeenCalledTimes(1);
    expect(useSessionStore.getState().status).toBe('anonymous');
    expect(useSessionStore.getState().session).toBeNull();
    await expect(loadRefreshToken()).resolves.toBeNull();
  });

  it('does not resurrect a session after sign-out wins a refresh race', async () => {
    const refreshResponse = deferred<AuthResponse>();
    authApiMock.refresh.mockReturnValue(refreshResponse.promise);

    const refresh = useSessionStore.getState().refresh();
    const refreshResult = expect(refresh).rejects.toMatchObject({
      name: 'RefreshSupersededError',
    });
    await waitForRefreshCall();
    await useSessionStore.getState().signOut();
    refreshResponse.resolve(response());
    await refreshResult;

    expect(useSessionStore.getState().status).toBe('anonymous');
    expect(useSessionStore.getState().session).toBeNull();
    await expect(loadRefreshToken()).resolves.toBeNull();
  });

  it('does not send another retry after sign-out changes the credential', async () => {
    jest.useFakeTimers();
    authApiMock.refresh.mockRejectedValueOnce(new ApiError(503, 'temporary'));

    const refresh = useSessionStore.getState().refresh();
    const refreshResult = expect(refresh).rejects.toMatchObject({
      name: 'RefreshSupersededError',
    });
    await waitForRefreshCall();
    await useSessionStore.getState().signOut();
    await jest.runAllTimersAsync();
    await refreshResult;

    expect(authApiMock.refresh).toHaveBeenCalledTimes(1);
    expect(useSessionStore.getState().status).toBe('anonymous');
  });

  it('keeps hydration retryable after a transient outage', async () => {
    jest.useFakeTimers();
    authApiMock.refresh.mockRejectedValue(new ApiError(503, 'temporarily unavailable'));
    useSessionStore.setState({
      error: null,
      mode: null,
      session: null,
      sessionEpoch: 0,
      status: 'hydrating',
    });

    const firstHydration = useSessionStore.getState().hydrate();
    await jest.runAllTimersAsync();
    await firstHydration;

    expect(useSessionStore.getState()).toEqual(
      expect.objectContaining({
        error: 'temporarily unavailable',
        session: null,
        status: 'hydration-error',
      }),
    );
    await expect(loadRefreshToken()).resolves.toBe('refresh-token');

    authApiMock.refresh.mockReset();
    authApiMock.refresh.mockResolvedValue(response());
    await useSessionStore.getState().hydrate();

    expect(useSessionStore.getState().status).toBe('authenticated');
    expect(useSessionStore.getState().session?.accessToken).toBe(
      'renewed-access-token',
    );
  });
});
