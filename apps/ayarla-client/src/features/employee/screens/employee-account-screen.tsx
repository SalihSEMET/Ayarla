import type { Href } from 'expo-router';

import { AccessAccountScreen } from '@/features/navigation/screens/access-account-screen';

export function EmployeeAccountScreen() {
  return <AccessAccountScreen roleLabel="Çalışan" operationsHref={'/employee/operations' as Href} />;
}
