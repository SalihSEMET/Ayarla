import { RoleGate } from '@/components/session/role-gate';

export default function EmployeeLayout() {
  return <RoleGate expectedMode="employee" />;
}
