import { authenticatedRequest } from './authenticated-api';
import type { CursorPage } from './contracts';

export type Invitation = { id: string; businessName: string; title: string; status: string; expiresAtUtc: string; recipientId: string };
export type TrustReport = { id: string; targetKind: 'User' | 'Review' | 'ChatMessage'; targetId: string; reason: string; status: string; decision: string | null; decisionReason: string | null; appealReason: string | null; appealDecisionReason: string | null; createdAtUtc: string; canAppeal: boolean; evidence: string | null };
export type UserBlock = { userId: string; reason: string; createdAtUtc: string };
export type BusinessTrust = { businessId: string; status: string; reason: string | null; appeal: string | null };
export const trustApi = {
  reportsPage: (admin: boolean, cursor: string | undefined, signal?: AbortSignal) => authenticatedRequest<CursorPage<TrustReport>>(`/api/v1/${admin ? 'platform-admin' : 'trust-center'}/reports/page`, { query: { cursor, pageSize: 30 }, signal }),
  invitations: (owner: boolean, signal?: AbortSignal, token?: string) => authenticatedRequest<Invitation[]>(`/api/employee-invitations${owner ? '/owner' : ''}`, { signal, query: { token } }),
  invite: (email: string, title: string) => authenticatedRequest<{ invitationId: string }>('/api/employee-invitations', { method: 'POST', body: { email, title } }),
  decideInvitation: (id: string, accept: boolean, token?: string) => authenticatedRequest<void>(`/api/employee-invitations/${id}/decision`, { method: 'POST', body: { accept, token } }),
  manageInvitation: (id: string, action: 'cancel' | 'renew', reason: string) => authenticatedRequest<void>(`/api/employee-invitations/${id}/${action}`, { method: 'POST', body: { reason } }),
  reports: (admin: boolean, signal?: AbortSignal) => authenticatedRequest<TrustReport[]>(`/api/${admin ? 'platform-admin' : 'trust-center'}/reports`, { signal }),
  report: (targetKind: TrustReport['targetKind'], targetId: string, reason: string) => authenticatedRequest<{ reportId: string }>('/api/trust-center/reports', { method: 'POST', body: { targetKind, targetId, reason } }),
  appeal: (id: string, reason: string) => authenticatedRequest<void>(`/api/trust-center/reports/${id}/appeal`, { method: 'POST', body: { reason } }),
  decideReport: (id: string, action: 'Dismiss' | 'Hide' | 'Suspend' | 'Restore' | 'Uphold', reason: string, appeal: boolean) => authenticatedRequest<void>(`/api/platform-admin/reports/${id}/${appeal ? 'appeal-decision' : 'decision'}`, { method: 'POST', body: { action, reason } }),
  blocks: (signal?: AbortSignal) => authenticatedRequest<UserBlock[]>('/api/trust-center/blocks', { signal }),
  block: (id: string, reason: string, remove = false) => authenticatedRequest<void>(`/api/trust-center/blocks/${id}${remove ? '/remove' : ''}`, { method: 'POST', body: { reason } }),
  business: (signal?: AbortSignal) => authenticatedRequest<BusinessTrust>('/api/trust-center/business', { signal }),
  businessAppeal: (reason: string) => authenticatedRequest<void>('/api/trust-center/business/appeal', { method: 'POST', body: { reason } }),
  decideBusiness: (id: string, status: string, reason: string, evidence: string) => authenticatedRequest<void>(`/api/platform-admin/businesses/${id}/decision`, { method: 'POST', body: { status, reason, evidence } }),
};
