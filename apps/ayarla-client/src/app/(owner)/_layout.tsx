import { RoleGate } from '@/components/session/role-gate';

export default function OwnerLayout() {
  return <RoleGate expectedMode="owner" />;
}
