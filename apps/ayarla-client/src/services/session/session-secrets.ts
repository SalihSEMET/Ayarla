import { randomUUID } from 'expo-crypto';

import { isolatedDemoEnabled } from '@/services/demo/demo-visit';

import { sessionStorage } from './session-storage';

const credentialEnvelopeVersion = 1;

type RefreshCredentialEnvelope = {
  refreshAttemptId?: string;
  refreshToken: string;
  version: typeof credentialEnvelopeVersion;
};

export type RefreshAttempt = Readonly<{
  refreshAttemptId: string;
  refreshToken: string;
}>;

export type SignOutCredential = Readonly<{
  persistedCredentialRemoved: boolean;
  refreshToken: string | null;
}>;

let credentialInMemory: RefreshCredentialEnvelope | null = null;
let credentialLoaded = false;
let credentialOperation: Promise<void> = Promise.resolve();

export function resetSessionSecretsForTesting() {
  credentialInMemory = null;
  credentialLoaded = false;
  credentialOperation = Promise.resolve();
}

function withCredentialLock<T>(operation: () => Promise<T>): Promise<T> {
  const result = credentialOperation.then(operation, operation);
  credentialOperation = result.then(
    () => undefined,
    () => undefined,
  );
  return result;
}

function normalizeNonEmptyString(value: unknown) {
  return typeof value === 'string' && value.trim() ? value : null;
}

function parseCredentialEnvelope(
  serializedCredential: string,
): RefreshCredentialEnvelope | null {
  try {
    const value = JSON.parse(serializedCredential) as unknown;
    if (typeof value !== 'object' || value === null || Array.isArray(value)) {
      return null;
    }

    const source = value as Record<string, unknown>;
    const refreshToken = normalizeNonEmptyString(source.refreshToken);
    const refreshAttemptId =
      source.refreshAttemptId === undefined
        ? undefined
        : normalizeNonEmptyString(source.refreshAttemptId);
    if (
      source.version !== credentialEnvelopeVersion ||
      !refreshToken ||
      (source.refreshAttemptId !== undefined && !refreshAttemptId)
    ) {
      return null;
    }

    return {
      ...(refreshAttemptId ? { refreshAttemptId } : {}),
      refreshToken,
      version: credentialEnvelopeVersion,
    };
  } catch {
    return null;
  }
}

function serializeCredential(credential: RefreshCredentialEnvelope) {
  return JSON.stringify(credential);
}

async function erasePersistedCredential() {
  if (isolatedDemoEnabled) return true; // Demo auth dies with this process/page.
  try {
    await sessionStorage.clearCredential();
    return true;
  } catch {
    // Some keychains can reject deletion while still allowing replacement.
    // An empty tombstone prevents a stale token from returning on restart.
    try {
      await sessionStorage.writeCredential('');
      return true;
    } catch {
      return false;
    }
  }
}

async function persistCredential(credential: RefreshCredentialEnvelope) {
  if (!isolatedDemoEnabled) await sessionStorage.writeCredential(serializeCredential(credential));
  credentialInMemory = credential;
  credentialLoaded = true;
}

async function loadCredentialUnderLock() {
  if (credentialLoaded) return credentialInMemory;

  if (isolatedDemoEnabled) { credentialLoaded = true; return null; }

  const storedCredential = await sessionStorage.readCredential();
  if (!storedCredential) {
    credentialInMemory = null;
    credentialLoaded = true;
    return null;
  }

  const envelope = parseCredentialEnvelope(storedCredential);
  if (envelope) {
    credentialInMemory = envelope;
    credentialLoaded = true;
    return envelope;
  }

  const normalizedStoredCredential = storedCredential.trim();
  if (
    normalizedStoredCredential.startsWith('{') ||
    normalizedStoredCredential.startsWith('[')
  ) {
    // Never reinterpret a corrupt or newer structured envelope as an opaque
    // legacy token and send it over the network.
    await erasePersistedCredential();
    credentialInMemory = null;
    credentialLoaded = true;
    return null;
  }

  // Older releases stored the opaque refresh token directly. Rewrite it as
  // one versioned envelope before publishing it to memory.
  const legacyRefreshToken = normalizeNonEmptyString(storedCredential);
  if (!legacyRefreshToken) {
    throw new Error('Saklanan oturum yenileme bilgisi okunamadı.');
  }

  const migratedCredential: RefreshCredentialEnvelope = {
    refreshToken: legacyRefreshToken,
    version: credentialEnvelopeVersion,
  };
  await persistCredential(migratedCredential);
  return migratedCredential;
}

export async function loadRefreshToken() {
  return withCredentialLock(async () => {
    const credential = await loadCredentialUnderLock();
    return credential?.refreshToken ?? null;
  });
}

export async function saveRefreshToken(refreshToken: string) {
  const normalizedRefreshToken = normalizeNonEmptyString(refreshToken);
  if (!normalizedRefreshToken) {
    throw new Error('Boş oturum yenileme bilgisi saklanamaz.');
  }

  await withCredentialLock(() =>
    persistCredential({
      refreshToken: normalizedRefreshToken,
      version: credentialEnvelopeVersion,
    }),
  );
}

export async function beginRefreshAttempt(): Promise<RefreshAttempt | null> {
  return withCredentialLock(async () => {
    const credential = await loadCredentialUnderLock();
    if (!credential) return null;

    if (credential.refreshAttemptId) {
      return {
        refreshAttemptId: credential.refreshAttemptId,
        refreshToken: credential.refreshToken,
      };
    }

    const refreshAttemptId = randomUUID();
    await persistCredential({ ...credential, refreshAttemptId });
    return { refreshAttemptId, refreshToken: credential.refreshToken };
  });
}

export async function completeRefreshAttempt(
  attempt: RefreshAttempt,
  nextRefreshToken: string,
) {
  const normalizedRefreshToken = normalizeNonEmptyString(nextRefreshToken);
  if (!normalizedRefreshToken) {
    throw new Error('Boş oturum yenileme bilgisi saklanamaz.');
  }

  return withCredentialLock(async () => {
    const current = await loadCredentialUnderLock();
    if (
      current?.refreshToken !== attempt.refreshToken ||
      current.refreshAttemptId !== attempt.refreshAttemptId
    ) {
      return false;
    }

    await persistCredential({
      refreshToken: normalizedRefreshToken,
      version: credentialEnvelopeVersion,
    });
    return true;
  });
}

export async function isRefreshAttemptCurrent(attempt: RefreshAttempt) {
  return withCredentialLock(async () => {
    const current = await loadCredentialUnderLock();
    return (
      current?.refreshToken === attempt.refreshToken &&
      current.refreshAttemptId === attempt.refreshAttemptId
    );
  });
}

export async function clearRefreshAttempt(attempt: RefreshAttempt) {
  return withCredentialLock(async () => {
    const current = await loadCredentialUnderLock();
    if (
      current?.refreshToken !== attempt.refreshToken ||
      current.refreshAttemptId !== attempt.refreshAttemptId
    ) {
      return false;
    }

    try {
      await erasePersistedCredential();
    } finally {
      credentialInMemory = null;
      credentialLoaded = true;
    }
    return true;
  });
}

async function removeRefreshTokenUnderLock() {
  let current: RefreshCredentialEnvelope | null = null;
  try {
    current = await loadCredentialUnderLock();
  } catch {
    // A keychain read failure must not prevent a best-effort durable erase.
  }

  const persistedCredentialRemoved = await erasePersistedCredential();
  if (persistedCredentialRemoved) {
    credentialInMemory = null;
    credentialLoaded = true;
  }
  return {
    persistedCredentialRemoved,
    refreshToken: current?.refreshToken ?? null,
  } satisfies SignOutCredential;
}

export async function clearRefreshToken() {
  await withCredentialLock(async () => {
    await removeRefreshTokenUnderLock();
    credentialInMemory = null;
    credentialLoaded = true;
  });
}

/**
 * Returns the exact token that won the lock and whether restart-safe removal
 * succeeded. The credential stays in memory when durable removal fails so the
 * caller can keep the current session active unless server revocation succeeds.
 */
export async function takeRefreshTokenForSignOut() {
  return withCredentialLock(removeRefreshTokenUnderLock);
}
