import { authenticatedRequest } from './authenticated-api';

export type NotificationCategory = 'appointments' | 'queue' | 'chat';
export type InboxNotification = Readonly<{
  id: string;
  idempotencyKey: string;
  category: NotificationCategory;
  type: string;
  title: string;
  body: string;
  targetUrl: string;
  actorUserId: string | null;
  occurredAtUtc: string;
  readAtUtc: string | null;
  recipientUserId: string;
  allowDevicePresentation?: boolean;
  timeZoneId?: string;
}>;
export type InboxPage = { items: InboxNotification[]; nextCursor: string | null; unreadCount: number };
export type NotificationPreference = { category: NotificationCategory; pushEnabled: boolean };

export const notificationInboxApi = {
  list: (cursor: string | null, signal?: AbortSignal) =>
    authenticatedRequest<InboxPage>('/api/notification-inbox', { query: { cursor, limit: 30 }, signal }),
  unread: (signal?: AbortSignal) =>
    authenticatedRequest<{ count: number }>('/api/notification-inbox/unread-count', { signal }),
  read: (id?: string, signal?: AbortSignal) =>
    authenticatedRequest<void>(id ? `/api/notification-inbox/${id}/read` : '/api/notification-inbox/read-all', { method: 'PUT', signal }),
  readConversation: (id: string, signal?: AbortSignal) =>
    authenticatedRequest<void>(`/api/notification-inbox/conversations/${id}/read`, { method: 'PUT', signal }),
  preferences: (signal?: AbortSignal) =>
    authenticatedRequest<NotificationPreference[]>('/api/notification-inbox/preferences', { signal }),
  updatePreference: (body: NotificationPreference) =>
    authenticatedRequest<void>('/api/notification-inbox/preferences', { body, method: 'PUT' }),
};
