import { useSessionStore } from '../session/session-store';

import { apiRequest, ApiError, type ApiRequestOptions } from './api-client';

let refreshPromise: Promise<void> | null = null;

async function refreshOnce() {
  refreshPromise ??= useSessionStore
    .getState()
    .refresh()
    .finally(() => {
      refreshPromise = null;
    });
  await refreshPromise;
}

export async function authenticatedRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<T> {
  const accessToken = useSessionStore.getState().session?.accessToken;
  if (!accessToken) {
    throw new ApiError(401, 'Bu işlem için oturum açmalısın.');
  }

  try {
    return await apiRequest<T>(path, { ...options, accessToken });
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 401) {
      throw error;
    }
  }

  await refreshOnce();
  const renewedAccessToken = useSessionStore.getState().session?.accessToken;
  if (!renewedAccessToken) {
    throw new ApiError(401, 'Oturumun sona erdi. Lütfen yeniden giriş yap.');
  }

  return apiRequest<T>(path, { ...options, accessToken: renewedAccessToken });
}
