import type { UserRole } from '@/services/api/contracts';
import { isolatedDemoEnabled } from '@/services/demo/demo-visit';

type AssuranceSession = {
  businessOwnerAssuranceRequired?: boolean;
  emailVerified?: boolean;
  mfaVerified?: boolean;
  roles: readonly UserRole[];
};

// This is the assurance gate only; callers still enforce role, tenant and suspension.
export function hasPrivilegedAccountAccess(session: AssuranceSession | null, mode: 'owner' | 'admin') {
  if (!session) return false;
  // Both the dedicated demo build and the server's response must allow it.
  // A normal build still always requires MFA for platform administrators.
  const demoBypass = isolatedDemoEnabled && session.businessOwnerAssuranceRequired === false;
  const required = !demoBypass && (mode === 'admin' || session.roles.includes('SuperAdmin') ||
    session.businessOwnerAssuranceRequired !== false);
  return !required || Boolean(session.emailVerified && session.mfaVerified);
}
