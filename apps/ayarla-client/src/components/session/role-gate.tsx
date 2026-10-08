import { Redirect, Slot, usePathname, useGlobalSearchParams, type Href } from 'expo-router';

import { marketplaceReturn } from '@/features/marketplace/navigation';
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
  const path = usePathname();
  const params = useGlobalSearchParams<{ employeeId?: string; serviceId?: string; date?: string }>();
  const search = new URLSearchParams();
  for (const key of ['employeeId', 'serviceId', 'date'] as const) if (typeof params[key] === 'string') search.set(key, params[key]);
  const target = expectedMode === 'customer' ? marketplaceReturn(search.size ? `${path}?${search}` : path) : null;
  const mode = useSessionStore((state) => state.mode);
  const status = useSessionStore((state) => state.status);
  const session = useSessionStore((state) => state.session);

  if (status !== 'authenticated') {
    return <Redirect href={(target ? `/sign-in?next=${encodeURIComponent(String(target))}` : '/sign-in') as Href} />;
  }
  if (mode !== expectedMode) {
    return <Redirect href={target ? `/select-access?next=${encodeURIComponent(String(target))}` as Href : getSessionHome(mode)} />;
  }
  if (session?.isTrustSuspended) return <Redirect href={'/trust-center' as Href} />;
  if ((expectedMode === 'owner' || expectedMode === 'admin') &&
      !hasPrivilegedAccountAccess(session, expectedMode)) {
    return <Redirect href={'/account-security' as Href} />;
  }

  return <Slot />;
}
