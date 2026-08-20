import { Redirect, Slot } from 'expo-router';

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

  if (status !== 'authenticated') {
    return <Redirect href="/sign-in" />;
  }
  if (mode !== expectedMode) {
    return <Redirect href={getSessionHome(mode)} />;
  }

  return <Slot />;
}
