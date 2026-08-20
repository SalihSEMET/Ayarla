import { apiRequest } from './api-client';
import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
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
  searchBusinesses: (request: BusinessSearchRequest) =>
    apiRequest<PagedResult<PublicBusiness>>('/api/discovery/businesses', {
      query: request,
    }),

  getBusiness: (businessId: string) =>
    apiRequest<PublicBusinessDetail>(`/api/discovery/businesses/${businessId}`),

  getAvailableSlots: (
    businessId: string,
    employeeId: string,
    serviceId: string,
    date: string,
  ) =>
    apiRequest<AvailableAppointmentSlot[]>('/api/appointment/available-slots', {
      query: { businessId, date, employeeId, serviceId },
    }),

  bookAppointment: (request: CreateAppointmentRequest) =>
    authenticatedRequest<CreateAppointmentResponse>('/api/appointment/book', {
      body: request,
      method: 'POST',
    }),

  getAppointments: () =>
    authenticatedRequest<CustomerAppointment[]>('/api/appointment/mine'),

  cancelAppointment: (appointmentId: string) =>
    authenticatedRequest<void>(`/api/appointment/${appointmentId}/cancel`, {
      method: 'PUT',
    }),

  getReviews: (businessId: string) =>
    apiRequest<Review[]>(`/api/review/business/${businessId}`),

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

  getConversations: () =>
    authenticatedRequest<Conversation[]>('/api/chat/conversations'),

  getMessages: (conversationId: string, beforeUtc?: string) =>
    authenticatedRequest<ChatMessage[]>(
      `/api/chat/conversations/${conversationId}/messages`,
      { query: { beforeUtc, pageSize: 50 } },
    ),

  sendMessage: (conversationId: string, clientMessageId: string, body: string) =>
    authenticatedRequest<ChatMessage>(
      `/api/chat/conversations/${conversationId}/messages`,
      {
        body: { body, clientMessageId },
        method: 'POST',
      },
    ),

  getReminders: () =>
    authenticatedRequest<AppointmentReminder[]>(
      '/api/notifications/appointment-reminders',
    ),
};
