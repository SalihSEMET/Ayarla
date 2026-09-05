import { useSessionStore } from '../session/session-store';

import { apiRequest, ApiError, type ApiRequestOptions } from './api-client';

type RequestSessionBoundary = Readonly<{
  mode: ReturnType<typeof useSessionStore.getState>['mode'];
  sessionEpoch: number;
  tenantId: string | null;
  userId: string;
}>;

function captureSessionBoundary(): RequestSessionBoundary | null {
  const state = useSessionStore.getState();
  return state.session
    ? {
        mode: state.mode,
        sessionEpoch: state.sessionEpoch,
        tenantId: state.session.tenantId,
        userId: state.session.userId,
      }
    : null;
}

function isSessionBoundaryCurrent(boundary: RequestSessionBoundary) {
  const state = useSessionStore.getState();
  return (
    state.status === 'authenticated' &&
    state.sessionEpoch === boundary.sessionEpoch &&
    state.mode === boundary.mode &&
    state.session?.userId === boundary.userId &&
    state.session.tenantId === boundary.tenantId
  );
}

function throwIfSessionBoundaryChanged(boundary: RequestSessionBoundary) {
  if (!isSessionBoundaryCurrent(boundary)) {
    throw new ApiError(
      401,
      'İstek tamamlanmadan önce oturum değişti. Lütfen işlemi yeniden dene.',
    );
  }
}

export async function authenticatedRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<T> {
  const boundary = captureSessionBoundary();
  const accessToken = useSessionStore.getState().session?.accessToken;
  if (!boundary || !accessToken) {
    throw new ApiError(401, 'Bu işlem için oturum açmalısın.');
  }

  try {
    const result = await apiRequest<T>(path, { ...options, accessToken });
    throwIfSessionBoundaryChanged(boundary);
    return result;
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 401) {
      throw error;
    }
  }

  throwIfSessionBoundaryChanged(boundary);
  if (useSessionStore.getState().session?.accessToken === accessToken) {
    await useSessionStore.getState().refresh();
  }
  throwIfSessionBoundaryChanged(boundary);
  const renewedAccessToken = useSessionStore.getState().session?.accessToken;
  if (!renewedAccessToken) {
    throw new ApiError(401, 'Oturumun sona erdi. Lütfen yeniden giriş yap.');
  }

  const result = await apiRequest<T>(path, {
    ...options,
    accessToken: renewedAccessToken,
  });
  throwIfSessionBoundaryChanged(boundary);
  return result;
}
