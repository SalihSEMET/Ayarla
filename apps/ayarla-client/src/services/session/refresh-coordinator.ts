import { ApiError } from '@/services/api/api-client';
import { authApi } from '@/services/api/auth-api';
import type { AuthResponse } from '@/services/api/contracts';

import {
  beginRefreshAttempt,
  clearRefreshAttempt,
  completeRefreshAttempt,
  isRefreshAttemptCurrent,
} from './session-secrets';

const maximumNetworkAttempts = 3;
const maximumRetryDelayMilliseconds = 5_000;
const retryDelayMilliseconds = [250, 750] as const;

type RefreshCoordinatorCallbacks = {
  onInvalidCredentials: () => Promise<void> | void;
  onRefreshSucceeded: (response: AuthResponse) => Promise<void> | void;
};

type ActiveRefresh = {
  callbacks: RefreshCoordinatorCallbacks;
  promise: Promise<void>;
};

let activeRefresh: ActiveRefresh | null = null;

export class RefreshSupersededError extends Error {
  constructor() {
    super('Oturum, yenileme tamamlanmadan önce değişti.');
    this.name = 'RefreshSupersededError';
  }
}

function isInvalidCredentialError(error: unknown): error is ApiError {
  return error instanceof ApiError && (error.status === 400 || error.status === 401);
}

function isTransientRefreshError(error: unknown): error is ApiError {
  return (
    error instanceof ApiError &&
    (error.status === 0 ||
      error.status === 409 ||
      error.status === 429 ||
      error.status >= 500)
  );
}

function getRetryDelay(error: ApiError, completedAttempts: number) {
  const serverDelay = error.retryAfterMilliseconds;
  if (serverDelay !== null) {
    return Math.min(serverDelay, maximumRetryDelayMilliseconds);
  }

  const index = Math.min(completedAttempts - 1, retryDelayMilliseconds.length - 1);
  return retryDelayMilliseconds[index] ?? retryDelayMilliseconds[0];
}

function wait(milliseconds: number) {
  return new Promise<void>((resolve) => setTimeout(resolve, milliseconds));
}

async function runRefresh(getCallbacks: () => RefreshCoordinatorCallbacks) {
  const attempt = await beginRefreshAttempt();
  if (!attempt) {
    await getCallbacks().onInvalidCredentials();
    throw new ApiError(401, 'Oturum yenileme bilgisi bulunamadı.');
  }

  let response: AuthResponse | null = null;
  for (let networkAttempt = 1; networkAttempt <= maximumNetworkAttempts; networkAttempt++) {
    if (!(await isRefreshAttemptCurrent(attempt))) {
      throw new RefreshSupersededError();
    }

    try {
      response = await authApi.refresh(attempt.refreshToken, attempt.refreshAttemptId);
      break;
    } catch (error) {
      if (isInvalidCredentialError(error)) {
        const cleared = await clearRefreshAttempt(attempt);
        if (!cleared) throw new RefreshSupersededError();
        await getCallbacks().onInvalidCredentials();
        throw error;
      }

      if (
        !isTransientRefreshError(error) ||
        networkAttempt === maximumNetworkAttempts
      ) {
        throw error;
      }

      await wait(getRetryDelay(error, networkAttempt));
    }
  }

  if (!response) {
    throw new Error('Oturum yenileme yanıtı alınamadı.');
  }

  const completed = await completeRefreshAttempt(attempt, response.refreshToken);
  if (!completed) throw new RefreshSupersededError();

  await getCallbacks().onRefreshSucceeded(response);
}

export function coordinateSessionRefresh(callbacks: RefreshCoordinatorCallbacks) {
  if (activeRefresh) {
    // All callers share the network/storage operation, while the newest store
    // boundary owns publication if the session changed during the request.
    activeRefresh.callbacks = callbacks;
    return activeRefresh.promise;
  }

  const entry: ActiveRefresh = {
    callbacks,
    promise: Promise.resolve(),
  };
  entry.promise = runRefresh(() => entry.callbacks).finally(() => {
    if (activeRefresh === entry) activeRefresh = null;
  });
  activeRefresh = entry;
  return entry.promise;
}
