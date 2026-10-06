import { create } from 'zustand';

import { ApiError } from '@/services/api/api-client';
import { authApi } from '@/services/api/auth-api';
import type {
  AuthResponse,
  LoginRequest,
  RegisterBusinessRequest,
  RegisterCustomerRequest,
  TenantAccess,
  UserRole,
} from '@/services/api/contracts';
import { getDeviceInstallationId } from '@/services/notifications/device-notifications';
import {
  getNextSessionEpoch,
  hasSessionQueryBoundaryChanged,
  type SessionQueryIdentity,
} from '@/services/query/query-keys';
import { clearSessionQueryBoundary } from '@/services/query/session-query-boundary';

import {
  coordinateSessionRefresh,
  RefreshSupersededError,
} from './refresh-coordinator';
import { inferSessionMode, type SessionMode } from './session-routing';
import {
  clearRefreshToken,
  saveRefreshToken,
  takeRefreshTokenForSignOut,
} from './session-secrets';

export type Session = {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshTokenExpiresAtUtc: string;
  userId: string;
  email: string;
  tenantId: string | null;
  roles: UserRole[];
  tenants: TenantAccess[];
  emailVerified?: boolean;
  mfaEnabled?: boolean;
  mfaVerified?: boolean;
  businessOwnerAssuranceRequired?: boolean;
  isTrustSuspended?: boolean;
};

type SessionStatus =
  | 'anonymous'
  | 'authenticated'
  | 'hydrating'
  | 'hydration-error';

type SessionState = {
  busy: boolean;
  error: string | null;
  mode: SessionMode | null;
  session: Session | null;
  sessionEpoch: number;
  status: SessionStatus;
  clearError: () => void;
  continueAsCustomer: () => Promise<void>;
  hydrate: () => Promise<void>;
  login: (request: LoginRequest) => Promise<void>;
  refresh: () => Promise<void>;
  registerBusiness: (request: RegisterBusinessRequest) => Promise<void>;
  registerCustomer: (request: RegisterCustomerRequest) => Promise<void>;
  selectTenant: (tenantId: string) => Promise<void>;
  showAccessSelection: () => Promise<void>;
  signOut: () => Promise<void>;
};

let hydrationPromise: Promise<void> | null = null;
let authenticationOperationVersion = 0;
let sessionBoundaryOperation: Promise<void> = Promise.resolve();
let signOutPromise: Promise<void> | null = null;

class SessionOperationSupersededError extends Error {
  constructor() {
    super('Oturum işlemi tamamlanmadan önce daha yeni bir işlem başlatıldı.');
    this.name = 'SessionOperationSupersededError';
  }
}

class SignOutDurabilityError extends Error {
  constructor() {
    super(
      'Oturum bu cihazda güvenli biçimde kapatılamadı. Bağlantını kontrol edip tekrar dene.',
    );
    this.name = 'SignOutDurabilityError';
  }
}

function withSessionBoundaryLock<T>(operation: () => Promise<T>): Promise<T> {
  const result = sessionBoundaryOperation.then(operation, operation);
  sessionBoundaryOperation = result.then(
    () => undefined,
    () => undefined,
  );
  return result;
}

function toSession(response: AuthResponse): Session {
  return {
    accessToken: response.accessToken,
    accessTokenExpiresAtUtc: response.accessTokenExpiresAtUtc,
    email: response.email,
    emailVerified: response.emailVerified ?? false,
    mfaEnabled: response.mfaEnabled ?? false,
    mfaVerified: response.mfaVerified ?? false,
    businessOwnerAssuranceRequired: response.businessOwnerAssuranceRequired ?? true,
    isTrustSuspended: response.isTrustSuspended ?? false,
    refreshTokenExpiresAtUtc: response.refreshTokenExpiresAtUtc,
    roles: response.roles,
    tenantId: response.tenantId,
    tenants: response.tenants,
    userId: response.userId,
  };
}

function getErrorMessage(error: unknown) {
  if (error instanceof ApiError || error instanceof Error) {
    return error.message;
  }
  return 'Beklenmeyen bir hata oluştu.';
}

function getSessionQueryIdentity(
  session: Session | null,
  mode: SessionMode | null,
): SessionQueryIdentity | null {
  return session && mode
    ? { mode, tenantId: session.tenantId, userId: session.userId }
    : null;
}

export const useSessionStore = create<SessionState>((set, get) => {
  const commitState = async (
    response: AuthResponse,
    preferredMode?: SessionMode | null,
    expectedOperationVersion = authenticationOperationVersion,
    persistRefreshToken = false,
  ) =>
    withSessionBoundaryLock(async () => {
      if (expectedOperationVersion !== authenticationOperationVersion) {
        throw new SessionOperationSupersededError();
      }

      if (persistRefreshToken) {
        await saveRefreshToken(response.refreshToken);
      }
      if (expectedOperationVersion !== authenticationOperationVersion) {
        throw new SessionOperationSupersededError();
      }

      const session = toSession(response);
      const canPreserveCustomer =
        preferredMode === 'customer' && session.roles.includes('Customer');
      const canPreserveSelection =
        preferredMode === 'selection' && session.tenants.length > 0;
      const mode =
        canPreserveCustomer || canPreserveSelection
          ? preferredMode
          : inferSessionMode(
              session.tenantId,
              session.roles,
              session.tenants.length,
            );
      const currentIdentity = getSessionQueryIdentity(get().session, get().mode);
      const nextIdentity = getSessionQueryIdentity(session, mode);
      if (hasSessionQueryBoundaryChanged(currentIdentity, nextIdentity)) {
        await clearSessionQueryBoundary();
      }
      if (expectedOperationVersion !== authenticationOperationVersion) {
        throw new SessionOperationSupersededError();
      }

      set((state) => ({
        busy: false,
        error: null,
        mode,
        session,
        sessionEpoch: getNextSessionEpoch(
          state.sessionEpoch,
          getSessionQueryIdentity(state.session, state.mode),
          nextIdentity,
        ),
        status: 'authenticated',
      }));
    });

  const commit = async (
    response: AuthResponse,
    preferredMode?: SessionMode | null,
    expectedOperationVersion = authenticationOperationVersion,
  ) => {
    await commitState(
      response,
      preferredMode,
      expectedOperationVersion,
      true,
    );
  };

  const transitionToAnonymous = (
    expectedOperationVersion = authenticationOperationVersion,
  ) =>
    withSessionBoundaryLock(async () => {
      if (expectedOperationVersion !== authenticationOperationVersion) return;
      await clearSessionQueryBoundary();
      if (expectedOperationVersion !== authenticationOperationVersion) return;
      set((state) => ({
        busy: false,
        error: null,
        mode: null,
        session: null,
        sessionEpoch: getNextSessionEpoch(
          state.sessionEpoch,
          getSessionQueryIdentity(state.session, state.mode),
          null,
        ),
        status: 'anonymous',
      }));
    });

  const runAuthentication = async (operation: () => Promise<AuthResponse>) => {
    const operationVersion = await withSessionBoundaryLock(async () => {
      const nextOperationVersion = ++authenticationOperationVersion;
      set({ busy: true, error: null });
      return nextOperationVersion;
    });
    try {
      await commit(await operation(), undefined, operationVersion);
    } catch (error) {
      if (operationVersion === authenticationOperationVersion) {
        set({ busy: false, error: getErrorMessage(error) });
      }
      throw error;
    }
  };

  return {
    busy: false,
    error: null,
    mode: null,
    session: null,
    sessionEpoch: 0,
    status: 'hydrating',

    clearError: () => set({ error: null }),

    continueAsCustomer: () =>
      withSessionBoundaryLock(async () => {
        const state = get();
        if (!state.session?.roles.includes('Customer') || state.mode === 'customer') {
          return;
        }
        await clearSessionQueryBoundary();
        set({
          mode: 'customer',
          sessionEpoch: getNextSessionEpoch(
            state.sessionEpoch,
            getSessionQueryIdentity(state.session, state.mode),
            getSessionQueryIdentity(state.session, 'customer'),
          ),
        });
      }),

    hydrate: async () => {
      if (get().status === 'authenticated') return;
      if (hydrationPromise) {
        await hydrationPromise;
        return;
      }

      set({ error: null, status: 'hydrating' });
      const operation = (async () => {
        try {
          await get().refresh();
        } catch (error) {
          // A 400/401 response already transitions to anonymous. Network,
          // timeout, throttling and server errors retain the credential and
          // expose a retryable bootstrap state instead.
          if (get().status === 'hydrating') {
            set({ error: getErrorMessage(error), status: 'hydration-error' });
          }
        }
      })();
      const trackedOperation = operation.finally(() => {
        if (hydrationPromise === trackedOperation) hydrationPromise = null;
      });
      hydrationPromise = trackedOperation;

      await hydrationPromise;
    },

    login: (request) => runAuthentication(() => authApi.login(request)),

    refresh: () => {
      if (signOutPromise) {
        return Promise.reject(new RefreshSupersededError());
      }
      const operationVersion = authenticationOperationVersion;
      return coordinateSessionRefresh({
        onInvalidCredentials: () => transitionToAnonymous(operationVersion),
        onRefreshSucceeded: (response) =>
          commitState(response, get().mode, operationVersion),
      });
    },

    registerBusiness: (request) =>
      runAuthentication(() => authApi.registerBusiness(request)),

    registerCustomer: (request) =>
      runAuthentication(() => authApi.registerCustomer(request)),

    selectTenant: async (tenantId) => {
      const accessToken = get().session?.accessToken;
      if (!accessToken) {
        throw new Error('Tenant seçmek için oturum açmalısın.');
      }
      await runAuthentication(() => authApi.selectTenant(accessToken, tenantId));
    },

    showAccessSelection: () =>
      withSessionBoundaryLock(async () => {
        const state = get();
        if (!state.session?.tenants.length || state.mode === 'selection') {
          return;
        }
        await clearSessionQueryBoundary();
        set({
          mode: 'selection',
          sessionEpoch: getNextSessionEpoch(
            state.sessionEpoch,
            getSessionQueryIdentity(state.session, state.mode),
            getSessionQueryIdentity(state.session, 'selection'),
          ),
        });
      }),

    signOut: () => {
      if (signOutPromise) return signOutPromise;

      const operation = withSessionBoundaryLock(async () => {
        ++authenticationOperationVersion;
        const deviceInstallationIdPromise = getDeviceInstallationId().catch(
          () => null,
        );
        const credential = await takeRefreshTokenForSignOut();

        let revokedByServer = false;
        if (credential.refreshToken) {
          const deviceInstallationId = await deviceInstallationIdPromise;
          try {
            await authApi.revoke(
              credential.refreshToken,
              deviceInstallationId ?? undefined,
            );
            revokedByServer = true;
          } catch {
            // Durable local removal is sufficient. If it failed too, the caller
            // receives a retryable error below instead of a false-success logout.
          }
        }

        if (!credential.persistedCredentialRemoved && !revokedByServer) {
          const error = new SignOutDurabilityError();
          set({ busy: false, error: error.message });
          throw error;
        }

        if (!credential.persistedCredentialRemoved) {
          // Server revocation made the retained token unusable. Clear the
          // matching in-process credential while this auth boundary is locked.
          await clearRefreshToken();
        }
        await clearSessionQueryBoundary();
        set((state) => ({
          busy: false,
          error: null,
          mode: null,
          session: null,
          sessionEpoch: getNextSessionEpoch(
            state.sessionEpoch,
            getSessionQueryIdentity(state.session, state.mode),
            null,
          ),
          status: 'anonymous',
        }));
      });
      const trackedOperation = operation.finally(() => {
        if (signOutPromise === trackedOperation) signOutPromise = null;
      });
      signOutPromise = trackedOperation;
      return trackedOperation;
    },
  };
});
