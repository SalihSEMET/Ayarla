import { Platform } from 'react-native';
import { create } from 'zustand';

import { apiConfig } from '@/services/api/api-config';

import { demoStartupFailureMessage } from './demo-errors';

// Build-time switch, OFF unless the separately deployed API also enables demo.
export const isolatedDemoEnabled = process.env.EXPO_PUBLIC_DEMO_MODE === 'true';
export const demoSessionHeader = 'X-Ayarla-Demo-Session';
const storageKey = `ayarla.demo-visit.v1:${apiConfig.baseUrl}`;
type Visit = { capability: string; expiresAtUtc: string };
type VisitState = {
  status: 'idle' | 'creating' | 'ready' | 'expired' | 'error' | 'resetting';
  visit: Visit | null;
  error: string | null;
  progress: string | null;
};
export const useDemoVisitStore = create<VisitState>(() => ({ status: 'idle', visit: null, error: null, progress: null }));
let creation: Promise<void> | null = null;

function validVisit(value: unknown): value is Visit {
  if (!value || typeof value !== 'object') return false;
  const row = value as Record<string, unknown>;
  return typeof row.capability === 'string' && /^[A-Za-z0-9_-]{43}$/.test(row.capability) &&
    typeof row.expiresAtUtc === 'string' && Number.isFinite(Date.parse(row.expiresAtUtc));
}

function readStored(): Visit | null {
  if (Platform.OS !== 'web' || typeof window === 'undefined') return null;
  const raw = window.sessionStorage.getItem(storageKey);
  if (!raw) return null;
  try {
    const value: unknown = JSON.parse(raw);
    return validVisit(value) ? value : null;
  } catch { return null; }
}

export function expireDemoVisit(expectedCapability?: string | null) {
  if (!isolatedDemoEnabled) return;
  const state = useDemoVisitStore.getState();
  if (state.status === 'resetting' || (expectedCapability && state.visit?.capability !== expectedCapability)) return;
  useDemoVisitStore.setState({ status: 'expired', error: 'Demo ziyaretin sona erdi. Yeni ziyaret başlangıç verisiyle açılır.' });
}

export function demoHeaders(): Record<string, string> {
  if (!isolatedDemoEnabled) return {};
  const { status, visit } = useDemoVisitStore.getState();
  if (status !== 'ready' || !visit || Date.parse(visit.expiresAtUtc) <= Date.now())
    return {}; // A render crossing expiry must not throw. The API fails closed.
  return { [demoSessionHeader]: visit.capability };
}

async function createVisit() {
  let allocated: Visit | null = null;
  try {
    // Direct fetch: normal apiRequest waits for this single-flight bootstrap,
    // so recursively calling it here would deadlock.
    let response: Response;
    for (let attempt = 0; ; attempt++) {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 15_000);
      try {
        response = await fetch(`${apiConfig.baseUrl}/api/demo/visits`, {
          method: 'POST', headers: { Accept: 'application/json' },
          credentials: 'omit', cache: 'no-store', signal: controller.signal,
        });
      } finally { clearTimeout(timeout); }
      if (response.status !== 503) break;
      const failure: unknown = await response.clone().json().catch(() => null);
      if (!failure || typeof failure !== 'object' || !('code' in failure) || failure.code !== 'demo-pool-preparing') break;
      // Only this explicit non-allocation response is safe to retry. Never
      // repeat a network timeout, ambiguous failure, full pool or user write.
      if (attempt >= 5) throw new Error('Hazır demo alanları henüz yenilenemedi. Biraz sonra tekrar deneyebilirsin.');
      useDemoVisitStore.setState({ progress: 'Hazır demo alanları yenileniyor. 15 saniye içinde yeniden kontrol edilecek.' });
      await new Promise(resolve => setTimeout(resolve, 15_000));
    }
    if (!response.ok) {
      const failure: unknown = await response.json().catch(() => null);
      const code = failure && typeof failure === 'object' && 'code' in failure ? failure.code : null;
      throw new Error(demoStartupFailureMessage(response.status, code));
    }
    const payload: unknown = await response.json();
    if (!validVisit(payload)) throw new Error('Sunucu geçerli bir demo ziyareti döndürmedi.');
    allocated = payload;
    if (Platform.OS === 'web' && typeof window !== 'undefined')
      window.sessionStorage.setItem(storageKey, JSON.stringify(allocated));
    useDemoVisitStore.setState({ status: 'ready', visit: allocated, error: null, progress: null });
  } catch (error) {
    // A storage failure must not leave an allocated slot intentionally occupied.
    if (allocated) void endRemoteVisit(allocated).catch(() => undefined);
    useDemoVisitStore.setState({ status: 'error', visit: null, progress: null,
      error: error instanceof Error && error.name === 'AbortError' ? 'Sunucu zamanında yanıt vermedi. Tekrar deneyebilirsin.'
        : error instanceof Error ? error.message : 'Demo başlatılamadı.' });
    throw error;
  }
}

export async function ensureDemoVisit() {
  if (!isolatedDemoEnabled) return;
  const state = useDemoVisitStore.getState();
  if (state.status === 'expired' || state.status === 'resetting') throw new Error(state.error ?? 'Yeni demo ziyareti gerekli.');
  if (state.visit) {
    if (Date.parse(state.visit.expiresAtUtc) <= Date.now()) { expireDemoVisit(); throw new Error('Demo ziyaretin sona erdi.'); }
    return;
  }
  if (creation) return creation;
  try {
    const stored = readStored();
    if (stored) {
      useDemoVisitStore.setState({ status: 'ready', visit: stored, error: null });
      if (Date.parse(stored.expiresAtUtc) <= Date.now()) { expireDemoVisit(); throw new Error('Demo ziyaretin sona erdi.'); }
      return;
    }
  } catch (error) {
    if (useDemoVisitStore.getState().status !== 'expired')
      useDemoVisitStore.setState({ status: 'error', error: 'Bu demo için tarayıcının sekme depolamasına izin vermelisin.' });
    throw error;
  }
  useDemoVisitStore.setState({ status: 'creating', error: null, progress: null });
  creation = createVisit().finally(() => { creation = null; });
  return creation;
}

async function endRemoteVisit(visit: Visit) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 10_000);
  try {
    const response = await fetch(`${apiConfig.baseUrl}/api/demo/visits/current`, {
      method: 'DELETE', credentials: 'omit', cache: 'no-store',
      headers: { [demoSessionHeader]: visit.capability }, signal: controller.signal,
    });
    if (!response.ok && response.status !== 409) throw new Error('Demo ziyaretin sunucuda kapatılamadı.');
  } finally { clearTimeout(timeout); }
}

export async function heartbeatDemoVisit(capability: string, signal: AbortSignal) {
  const current = useDemoVisitStore.getState();
  if (current.status !== 'ready' || current.visit?.capability !== capability) return;
  const response = await fetch(`${apiConfig.baseUrl}/api/demo/visits/current/heartbeat`, {
    method: 'POST', credentials: 'omit', cache: 'no-store', signal,
    headers: { [demoSessionHeader]: capability, Accept: 'application/json' },
  });
  if (signal.aborted) return;
  if (response.status === 409) { expireDemoVisit(capability); return; }
  // A transient outage/429, or the old API during staged rollout, must not
  // silently start another visit or overwrite this visit's current deadline.
  if (!response.ok) return;
  const data: unknown = await response.json();
  const state = useDemoVisitStore.getState();
  if (signal.aborted || state.status !== 'ready' || state.visit?.capability !== capability ||
      !data || typeof data !== 'object' || !('expiresAtUtc' in data) || typeof data.expiresAtUtc !== 'string' ||
      !Number.isFinite(Date.parse(data.expiresAtUtc))) return;
  const visit = { ...state.visit, expiresAtUtc: data.expiresAtUtc };
  if (Platform.OS === 'web' && typeof window !== 'undefined') window.sessionStorage.setItem(storageKey, JSON.stringify(visit));
  useDemoVisitStore.setState({ visit });
}

export async function discardDemoVisit() {
  const visit = useDemoVisitStore.getState().visit;
  // Expired/closed slots are reclaimed in the background. A network failure cannot
  // reconnect this browser to the old workspace after its capability is erased.
  if (visit) await endRemoteVisit(visit).catch(() => undefined);
  if (Platform.OS === 'web' && typeof window !== 'undefined') window.sessionStorage.removeItem(storageKey);
  // Keep a reset boundary closed until reload/explicit native re-bootstrap. A
  // late request from the old page must not silently allocate a new workspace.
  const resetting = useDemoVisitStore.getState().status === 'resetting';
  useDemoVisitStore.setState({ status: resetting ? 'resetting' : 'idle', visit: null, error: null });
}
