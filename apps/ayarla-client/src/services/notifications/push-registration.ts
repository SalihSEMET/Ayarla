import { create } from 'zustand';

import { pushDeviceApi } from '@/services/api/push-device-api';
import { useSessionStore } from '@/services/session/session-store';

import {
  getDeviceInstallationId,
  getDevicePushRegistration,
} from './device-notifications';

type RegistrationState = { status: 'idle' | 'registering' | 'registered' | 'unavailable' | 'error'; error: string | null };
export const usePushRegistrationState = create<RegistrationState>(() => ({ status: 'idle', error: null }));
let pending: { identity: string; controller: AbortController; promise: Promise<boolean> } | null = null;

export function cancelPushRegistration() {
  pending?.controller.abort();
  pending = null;
  usePushRegistrationState.setState({ status: 'idle', error: null });
}

export function syncCurrentPushDevice(): Promise<boolean> {
  const state = useSessionStore.getState();
  if (!state.session || state.status !== 'authenticated') return Promise.resolve(false);
  const userId = state.session.userId;
  const epoch = state.sessionEpoch;
  const identity = `${userId}:${epoch}`;
  if (pending?.identity === identity) return pending.promise;
  pending?.controller.abort();
  const controller = new AbortController();
  const current = () => !controller.signal.aborted &&
    useSessionStore.getState().session?.userId === userId &&
    useSessionStore.getState().sessionEpoch === epoch;
  usePushRegistrationState.setState({ status: 'registering', error: null });
  const promise = (async () => {
    try {
      // The native SDK does not accept AbortSignal; bound the await and ignore its
      // late result. Session checks still run before any backend registration.
      const registration = await withRegistrationDeadline(getDevicePushRegistration(), controller.signal);
      if (!current()) return false;
      if (!registration) {
        usePushRegistrationState.setState({ status: 'unavailable', error: null });
        return false;
      }
      await pushDeviceApi.register(registration, controller.signal);
      if (!current()) return false;
      usePushRegistrationState.setState({ status: 'registered', error: null });
      return true;
    } catch {
      if (current()) usePushRegistrationState.setState({ status: 'error',
        error: 'Cihaz bildirim kaydı tamamlanamadı. Bağlantını kontrol et; yeniden denenecek.' });
      return false;
    } finally {
      if (pending?.controller === controller) pending = null;
    }
  })();
  pending = { identity, controller, promise };
  return promise;
}

async function withRegistrationDeadline<T>(operation: Promise<T>, signal: AbortSignal): Promise<T> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  let abort = () => {};
  try {
    return await new Promise<T>((resolve, reject) => {
      abort = () => reject(new Error('Bildirim kaydı iptal edildi.'));
      timer = setTimeout(() => reject(new Error('Bildirim kaydı zaman aşımına uğradı.')), 20_000);
      signal.addEventListener('abort', abort, { once: true });
      if (signal.aborted) abort();
      operation.then(resolve, reject);
    });
  } finally {
    clearTimeout(timer);
    signal.removeEventListener('abort', abort);
  }
}

export async function unregisterCurrentPushDevice() {
  try {
    const installationId = await getDeviceInstallationId();
    if (installationId) await pushDeviceApi.unregister(installationId);
  } catch {
    // Signing out must still succeed when the device is offline.
  }
}
