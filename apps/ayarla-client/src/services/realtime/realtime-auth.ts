import { useSessionStore } from '@/services/session/session-store';

let refreshPromise: Promise<void> | null = null;

export async function getRealtimeAccessToken() {
  let session = useSessionStore.getState().session;
  if (!session) return '';

  const expiresAt = new Date(session.accessTokenExpiresAtUtc).getTime();
  if (expiresAt <= Date.now() + 30_000) {
    refreshPromise ??= useSessionStore
      .getState()
      .refresh()
      .finally(() => {
        refreshPromise = null;
      });
    await refreshPromise;
    session = useSessionStore.getState().session;
  }

  return session?.accessToken ?? '';
}
