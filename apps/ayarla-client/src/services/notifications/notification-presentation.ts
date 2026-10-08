import { marketplaceReturn } from '@/features/marketplace/navigation';

// Shared, bounded, user-scoped claims for foreground push and SignalR.
// Background presentation by the operating system is not exactly-once.
const claims = new Map<string, number>();
const lifetime = 48 * 60 * 60 * 1000;

export function claimNotificationPresentation(userId: string, idempotencyKey: string) {
  if (!userId || !idempotencyKey || idempotencyKey.length > 200) return false;
  const now = Date.now();
  for (const [key, seenAt] of claims) if (seenAt < now - lifetime) claims.delete(key);
  const key = `${userId}:${idempotencyKey}`;
  if (claims.has(key)) return false;
  claims.set(key, now);
  if (claims.size > 512) claims.delete(claims.keys().next().value!);
  return true;
}

export function forgetNotificationPresentation(userId: string, idempotencyKey: string) {
  claims.delete(`${userId}:${idempotencyKey}`);
}

export function getSafeNotificationUrl(value: unknown): string | null {
  if (typeof value !== 'string') return null;
  return marketplaceReturn(value) || value === '/notifications' || /^\/(customer|owner|employee)(\/[a-zA-Z0-9_-]+)*$/.test(value)
    ? value : null;
}
