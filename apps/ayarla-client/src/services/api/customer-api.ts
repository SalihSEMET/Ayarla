import { apiRequest } from './api-client';
import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
  CursorPage,
  AppointmentReminder,
  AvailableAppointmentSlot,
  BusinessSearchRequest,
  ChatMessage,
  Conversation,
  CreateAppointmentRequest,
  CreateAppointmentResponse,
  CreateReviewRequest,
  CustomerAppointment,
  PagedResult,
  PublicBusiness,
  PublicBusinessDetail,
  Review,
} from './contracts';

export const customerApi = {
  getReviewsPage: (businessId: string, cursor: string | undefined, signal?: AbortSignal) =>
    apiRequest<CursorPage<Review>>(`/api/v1/review/business/${businessId}/page`, { query: { cursor, pageSize: 30 }, signal }),
  getConversationsPage: (cursor: string | undefined, signal?: AbortSignal) =>
    authenticatedRequest<CursorPage<Conversation>>('/api/v1/chat/conversations/page', { query: { cursor, pageSize: 30 }, signal }),
  searchBusinesses: (request: BusinessSearchRequest, signal?: AbortSignal) =>
    apiRequest<PagedResult<PublicBusiness>>('/api/discovery/businesses', {
      query: request,
      signal,
    }),

  getBusiness: (businessId: string, signal?: AbortSignal) =>
    apiRequest<PublicBusinessDetail>(`/api/discovery/businesses/${businessId}`, {
      signal,
    }),

  getAvailableSlots: (
    businessId: string,
    employeeId: string,
    serviceId: string,
    date: string,
    signal?: AbortSignal,
  ) =>
    apiRequest<AvailableAppointmentSlot[]>('/api/appointment/available-slots', {
      query: { businessId, date, employeeId, serviceId },
      signal,
    }),

  bookAppointment: (request: CreateAppointmentRequest) =>
    authenticatedRequest<CreateAppointmentResponse>('/api/appointment/book', {
      body: request,
      method: 'POST',
    }),

  getAppointments: (signal?: AbortSignal) =>
    authenticatedRequest<CustomerAppointment[]>('/api/appointment/mine', { signal }),

  cancelAppointment: (appointmentId: string, reason: string) =>
    authenticatedRequest<void>(`/api/appointment/${appointmentId}/cancel`, {
      body: { reason },
      method: 'PUT',
    }),

  getReviews: (businessId: string, signal?: AbortSignal) =>
    apiRequest<Review[]>(`/api/review/business/${businessId}`, { signal }),

  createReview: (request: CreateReviewRequest) =>
    authenticatedRequest<ApiMessage>('/api/review', {
      body: request,
      method: 'POST',
    }),

  startConversation: (businessId: string) =>
    authenticatedRequest<Conversation>('/api/chat/conversations', {
      body: { businessId },
      method: 'POST',
    }),

  getConversations: (signal?: AbortSignal) =>
    authenticatedRequest<Conversation[]>('/api/chat/conversations', { signal }),

  getMessages: (
    conversationId: string,
    beforeUtc?: string,
    signal?: AbortSignal,
    beforeMessageId?: string,
  ) =>
    authenticatedRequest<ChatMessage[]>(
      `/api/chat/conversations/${conversationId}/messages`,
      { query: { beforeUtc, beforeMessageId, pageSize: 50 }, signal },
    ),

  sendMessage: (conversationId: string, clientMessageId: string, body: string) =>
    authenticatedRequest<ChatMessage>(
      `/api/chat/conversations/${conversationId}/messages`,
      {
        body: { body, clientMessageId },
        method: 'POST',
      },
    ),

  getReminders: (signal?: AbortSignal) =>
    authenticatedRequest<AppointmentReminder[]>(
      '/api/notifications/appointment-reminders',
      { signal },
    ),
};
