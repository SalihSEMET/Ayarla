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

import { inferSessionMode, type SessionMode } from './session-routing';
import {
  clearRefreshToken,
  loadRefreshToken,
  saveRefreshToken,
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
};

type SessionStatus = 'anonymous' | 'authenticated' | 'hydrating';

type SessionState = {
  busy: boolean;
  error: string | null;
  mode: SessionMode | null;
  session: Session | null;
  status: SessionStatus;
  clearError: () => void;
  continueAsCustomer: () => void;
  hydrate: () => Promise<void>;
  login: (request: LoginRequest) => Promise<void>;
  refresh: () => Promise<void>;
  registerBusiness: (request: RegisterBusinessRequest) => Promise<void>;
  registerCustomer: (request: RegisterCustomerRequest) => Promise<void>;
  selectTenant: (tenantId: string) => Promise<void>;
  showAccessSelection: () => void;
  signOut: () => Promise<void>;
};

let hydrationPromise: Promise<void> | null = null;

function toSession(response: AuthResponse): Session {
  return {
    accessToken: response.accessToken,
    accessTokenExpiresAtUtc: response.accessTokenExpiresAtUtc,
    email: response.email,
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

export const useSessionStore = create<SessionState>((set, get) => {
  const commit = async (
    response: AuthResponse,
    preferredMode?: SessionMode | null,
  ) => {
    await saveRefreshToken(response.refreshToken);
    const session = toSession(response);
    const canPreserveCustomer =
      preferredMode === 'customer' && session.roles.includes('Customer');
    const canPreserveSelection =
      preferredMode === 'selection' && session.tenants.length > 0;
    set({
      busy: false,
      error: null,
      mode:
        canPreserveCustomer || canPreserveSelection
          ? preferredMode
          : inferSessionMode(session.tenantId, session.roles, session.tenants.length),
      session,
      status: 'authenticated',
    });
  };

  const runAuthentication = async (operation: () => Promise<AuthResponse>) => {
    set({ busy: true, error: null });
    try {
      await commit(await operation());
    } catch (error) {
      set({ busy: false, error: getErrorMessage(error) });
      throw error;
    }
  };

  return {
    busy: false,
    error: null,
    mode: null,
    session: null,
    status: 'hydrating',

    clearError: () => set({ error: null }),

    continueAsCustomer: () => {
      const session = get().session;
      if (session?.roles.includes('Customer')) {
        set({ mode: 'customer' });
      }
    },

    hydrate: async () => {
      hydrationPromise ??= (async () => {
        try {
          const refreshToken = await loadRefreshToken();
          if (!refreshToken) {
            set({ status: 'anonymous' });
            return;
          }
          await commit(await authApi.refresh(refreshToken));
        } catch {
          await clearRefreshToken();
          set({ mode: null, session: null, status: 'anonymous' });
        }
      })();

      await hydrationPromise;
    },

    login: (request) => runAuthentication(() => authApi.login(request)),

    refresh: async () => {
      const refreshToken = await loadRefreshToken();
      if (!refreshToken) {
        set({ mode: null, session: null, status: 'anonymous' });
        throw new Error('Oturum yenileme bilgisi bulunamadı.');
      }

      try {
        await commit(await authApi.refresh(refreshToken), get().mode);
      } catch (error) {
        await clearRefreshToken();
        set({ mode: null, session: null, status: 'anonymous' });
        throw error;
      }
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

    showAccessSelection: () => {
      if (get().session?.tenants.length) {
        set({ mode: 'selection' });
      }
    },

    signOut: async () => {
      const refreshToken = await loadRefreshToken();
      const deviceInstallationId = await getDeviceInstallationId();
      await clearRefreshToken();
      set({
        busy: false,
        error: null,
        mode: null,
        session: null,
        status: 'anonymous',
      });

      if (refreshToken) {
        try {
          await authApi.revoke(refreshToken, deviceInstallationId ?? undefined);
        } catch {
          // Local credentials are already gone. A failed best-effort revoke
          // must not keep the user signed in on this device.
        }
      }
    },
  };
});
