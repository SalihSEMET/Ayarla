import { useMemo } from 'react';

import type {
  SessionQueryIdentity,
  SessionQueryScope,
} from '@/services/query/query-keys';
import { useSessionStore } from '@/services/session/session-store';

function toIdentity(
  userId: string | undefined,
  tenantId: string | null | undefined,
  mode: SessionQueryIdentity['mode'] | null,
): SessionQueryIdentity | null {
  if (!userId || !mode || tenantId === undefined) return null;
  return { mode, tenantId, userId };
}

export function useOptionalSessionQueryScope(): SessionQueryScope | null {
  const mode = useSessionStore((state) => state.mode);
  const sessionEpoch = useSessionStore((state) => state.sessionEpoch);
  const tenantId = useSessionStore((state) => state.session?.tenantId);
  const userId = useSessionStore((state) => state.session?.userId);

  return useMemo(() => {
    const identity = toIdentity(userId, tenantId, mode);
    return identity ? { ...identity, sessionEpoch } : null;
  }, [mode, sessionEpoch, tenantId, userId]);
}

export function useSessionQueryScope(): SessionQueryScope {
  const scope = useOptionalSessionQueryScope();
  if (!scope) {
    throw new Error('Authenticated query rendered without a session scope.');
  }
  return scope;
}

export function isCurrentSessionQueryScope(scope: SessionQueryScope) {
  const state = useSessionStore.getState();
  const session = state.session;
  return (
    session !== null &&
    state.mode === scope.mode &&
    state.sessionEpoch === scope.sessionEpoch &&
    session.tenantId === scope.tenantId &&
    session.userId === scope.userId
  );
}
