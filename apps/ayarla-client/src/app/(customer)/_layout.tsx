import { RoleGate } from '@/components/session/role-gate';

export default function CustomerLayout() {
  return <RoleGate expectedMode="customer" />;
}
