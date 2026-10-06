import { apiRequest } from './api-client';
import { authenticatedRequest } from './authenticated-api';

export type AccountSecurity = { email: string; emailVerified: boolean; mfaEnabled: boolean; mfaRequired: boolean };
export type AccountSession = { familyId: string; tenantId: string | null; createdAtUtc: string; expiresAtUtc: string; isCurrent: boolean; mfaVerified: boolean };
export type MfaEnrollment = { secret: string; authenticatorUri: string };

const root = '/api/account-security';
export const accountSecurityApi = {
  profile: (signal?: AbortSignal) => authenticatedRequest<AccountSecurity>(root, { signal }),
  sessions: (signal?: AbortSignal) => authenticatedRequest<AccountSession[]>(`${root}/sessions`, { signal }),
  forgot: (email: string) => apiRequest<{ message: string }>(`${root}/forgot-password`, { method: 'POST', body: { email } }),
  verifyEmail: (token: string) => apiRequest<void>(`${root}/verify-email`, { method: 'POST', body: { token } }),
  resetPassword: (token: string, newPassword: string) => apiRequest<void>(`${root}/reset-password`, { method: 'POST', body: { token, newPassword } }),
  requestVerification: () => authenticatedRequest<void>(`${root}/request-email-verification`, { method: 'POST' }),
  changePassword: (currentPassword: string, newPassword: string, mfaCode: string) => authenticatedRequest<void>(`${root}/change-password`, { method: 'POST', body: { currentPassword, newPassword, mfaCode } }),
  revoke: (familyId?: string) => authenticatedRequest<void>(`${root}/sessions${familyId ? `/${familyId}` : ''}`, { method: 'DELETE' }),
  enroll: (password: string, code: string) => authenticatedRequest<MfaEnrollment>(`${root}/mfa/enroll`, { method: 'POST', body: { password, code } }),
  confirm: (password: string, code: string) => authenticatedRequest<string[]>(`${root}/mfa/confirm`, { method: 'POST', body: { password, code } }),
};
