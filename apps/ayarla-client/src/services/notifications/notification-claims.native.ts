import * as Crypto from 'expo-crypto';
import * as SecureStore from 'expo-secure-store';

import { claimNotificationPresentation, forgetNotificationPresentation } from './notification-presentation';

let queue: Promise<unknown> = Promise.resolve();
const lifetime = 48 * 60 * 60 * 1000;

async function storage(userId: string, key: string) {
  const digest = async (value: string) => (await Crypto.digestStringAsync(
    Crypto.CryptoDigestAlgorithm.SHA256, value)).slice(0, 32);
  const storageKey = `ayarla.notification-claims.${await digest(userId)}`;
  const hash = await digest(key);
  let entries: [string, number][] = [];
  try {
    const saved: unknown = JSON.parse((await SecureStore.getItemAsync(storageKey)) ?? '[]');
    if (Array.isArray(saved)) entries = saved.filter((entry): entry is [string, number] =>
      Array.isArray(entry) && typeof entry[0] === 'string' && /^[a-f0-9]{32}$/.test(entry[0]) &&
      typeof entry[1] === 'number' && entry[1] > Date.now() - lifetime).slice(-32);
  } catch { /* Bounded in-memory deduplication remains available. */ }
  return { entries, hash, storageKey };
}

export function claimNativeNotification(userId: string, key: string): Promise<boolean> {
  const result = queue.then(async () => {
    if (!claimNotificationPresentation(userId, key)) return false;
    const { entries, hash, storageKey } = await storage(userId, key);
    if (entries.some(([entry]) => entry === hash)) return false;
    try {
      await SecureStore.setItemAsync(storageKey, JSON.stringify([...entries, [hash, Date.now()]].slice(-32)));
    } catch { /* OS storage errors must not hide the durable in-app inbox. */ }
    return true;
  });
  queue = result.catch(() => undefined);
  return result;
}

export function releaseNativeNotification(userId: string, key: string) {
  const result = queue.then(async () => {
    forgetNotificationPresentation(userId, key);
    const { entries, hash, storageKey } = await storage(userId, key);
    try { await SecureStore.setItemAsync(storageKey, JSON.stringify(entries.filter(([entry]) => entry !== hash))); }
    catch { /* A failed local alert does not remove the durable inbox record. */ }
  });
  queue = result.catch(() => undefined);
  return result;
}
