import { Redirect, Slot, type Href } from 'expo-router';

import { hasPrivilegedAccountAccess } from '@/services/session/session-assurance';
import {
  getSessionHome,
  type SessionMode,
} from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

type RoleGateProps = {
  expectedMode: Exclude<SessionMode, 'selection'>;
};

export function RoleGate({ expectedMode }: RoleGateProps) {
  const mode = useSessionStore((state) => state.mode);
  const status = useSessionStore((state) => state.status);
  const session = useSessionStore((state) => state.session);

  if (status !== 'authenticated') {
    return <Redirect href="/sign-in" />;
  }
  if (mode !== expectedMode) {
    return <Redirect href={getSessionHome(mode)} />;
  }
  if (session?.isTrustSuspended) return <Redirect href={'/trust-center' as Href} />;
  if ((expectedMode === 'owner' || expectedMode === 'admin') &&
      !hasPrivilegedAccountAccess(session, expectedMode)) {
    return <Redirect href={'/account-security' as Href} />;
  }

  return <Slot />;
}
