import type { UserRole } from '@/services/api/contracts';

export type SessionMode = 'admin' | 'customer' | 'employee' | 'owner' | 'selection';

export function inferSessionMode(
  tenantId: string | null,
  roles: UserRole[],
  tenantCount: number,
): SessionMode {
  if (!tenantId && tenantCount > 1) {
    return 'selection';
  }
  if (roles.includes('SuperAdmin')) {
    return 'admin';
  }
  if (tenantId && roles.includes('BusinessOwner')) {
    return 'owner';
  }
  if (tenantId && roles.includes('Employee')) {
    return 'employee';
  }
  return 'customer';
}

export function getSessionHome(mode: SessionMode | null) {
  const routes = {
    admin: '/admin',
    customer: '/customer',
    employee: '/employee',
    owner: '/owner',
    selection: '/select-access',
  } as const;

  return mode ? routes[mode] : '/';
}

export function getSessionAccount(mode: SessionMode | null) {
  if (!mode) return '/discover';
  if (mode === 'selection') return '/select-access';
  if (mode === 'owner') return '/owner/more';
  return `${getSessionHome(mode)}/account` as '/customer/account' | '/employee/account' | '/admin/account';
}
