import { RoleGate } from '@/components/session/role-gate';

export default function AdminLayout() {
  return <RoleGate expectedMode="admin" />;
}
