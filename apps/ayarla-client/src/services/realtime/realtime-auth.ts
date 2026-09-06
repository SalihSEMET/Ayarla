import { useSessionStore } from '@/services/session/session-store';

export async function getRealtimeAccessToken() {
  let session = useSessionStore.getState().session;
  if (!session) return '';

  const expiresAt = new Date(session.accessTokenExpiresAtUtc).getTime();
  if (expiresAt <= Date.now() + 30_000) {
    await useSessionStore.getState().refresh();
    session = useSessionStore.getState().session;
  }

  return session?.accessToken ?? '';
}
