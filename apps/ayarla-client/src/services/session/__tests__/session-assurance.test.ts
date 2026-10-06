import { hasPrivilegedAccountAccess } from '../session-assurance';

const owner = { emailVerified: false, mfaVerified: false, roles: ['BusinessOwner'] } as const;

describe('hasPrivilegedAccountAccess', () => {
  it('allows password-only owner access only when the API explicitly relaxes assurance', () => {
    expect(hasPrivilegedAccountAccess({ ...owner, businessOwnerAssuranceRequired: false }, 'owner')).toBe(true);
  });

  it('fails closed for older API responses or required assurance', () => {
    expect(hasPrivilegedAccountAccess(owner, 'owner')).toBe(false);
    expect(hasPrivilegedAccountAccess({ ...owner, businessOwnerAssuranceRequired: true }, 'owner')).toBe(false);
  });

  it('never relaxes admin or combined SuperAdmin/owner sessions', () => {
    const relaxed = { ...owner, businessOwnerAssuranceRequired: false };
    expect(hasPrivilegedAccountAccess(relaxed, 'admin')).toBe(false);
    expect(hasPrivilegedAccountAccess({ ...relaxed, roles: ['BusinessOwner', 'SuperAdmin'] }, 'owner')).toBe(false);
  });

  it('requires both real verification signals when assurance is required', () => {
    expect(hasPrivilegedAccountAccess({ ...owner, emailVerified: true }, 'owner')).toBe(false);
    expect(hasPrivilegedAccountAccess({ ...owner, mfaVerified: true }, 'owner')).toBe(false);
    expect(hasPrivilegedAccountAccess({ ...owner, emailVerified: true, mfaVerified: true }, 'owner')).toBe(true);
  });

  it('does not grant access without a session', () => {
    expect(hasPrivilegedAccountAccess(null, 'owner')).toBe(false);
  });
});
