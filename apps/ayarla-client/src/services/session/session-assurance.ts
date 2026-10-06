import type { UserRole } from '@/services/api/contracts';

type AssuranceSession = {
  businessOwnerAssuranceRequired?: boolean;
  emailVerified?: boolean;
  mfaVerified?: boolean;
  roles: readonly UserRole[];
};

// This is the assurance gate only; callers still enforce role, tenant and suspension.
export function hasPrivilegedAccountAccess(session: AssuranceSession | null, mode: 'owner' | 'admin') {
  if (!session) return false;
  const required = mode === 'admin' || session.roles.includes('SuperAdmin') ||
    session.businessOwnerAssuranceRequired !== false;
  return !required || Boolean(session.emailVerified && session.mfaVerified);
}
