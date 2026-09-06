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
  corePromise: Promise<RefreshCoreOutcome>;
  subscriberCount: number;
};

type RefreshCoreOutcome =
  | Readonly<{ error: ApiError; kind: 'invalid-credentials' }>
  | Readonly<{ kind: 'succeeded'; response: AuthResponse }>;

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
      error.status === 408 ||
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

async function runRefreshCore(): Promise<RefreshCoreOutcome> {
  const attempt = await beginRefreshAttempt();
  if (!attempt) {
    return {
      error: new ApiError(401, 'Oturum yenileme bilgisi bulunamadı.'),
      kind: 'invalid-credentials',
    };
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
        return { error, kind: 'invalid-credentials' };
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

  return { kind: 'succeeded', response };
}

async function publishRefreshOutcome(
  corePromise: Promise<RefreshCoreOutcome>,
  callbacks: RefreshCoordinatorCallbacks,
) {
  const outcome = await corePromise;
  if (outcome.kind === 'succeeded') {
    await callbacks.onRefreshSucceeded(outcome.response);
    return;
  }

  try {
    await callbacks.onInvalidCredentials();
  } finally {
    // Every subscriber observes the same definitive credential error even if
    // its boundary-specific publication was itself superseded or rejected.
    throw outcome.error;
  }
}

export function coordinateSessionRefresh(callbacks: RefreshCoordinatorCallbacks) {
  let entry = activeRefresh;
  if (!entry) {
    entry = {
      corePromise: runRefreshCore(),
      subscriberCount: 0,
    };
    activeRefresh = entry;
  }

  entry.subscriberCount += 1;
  return publishRefreshOutcome(entry.corePromise, callbacks).finally(() => {
    entry.subscriberCount -= 1;
    if (activeRefresh === entry && entry.subscriberCount === 0) {
      activeRefresh = null;
    }
  });
}
