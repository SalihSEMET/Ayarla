import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
  CursorPage,
  AppointmentLifecycleAction,
  AttendanceQrCode,
  AttendanceShift,
  BusinessOpeningHourInput,
  BusinessProfile,
  DashboardStats,
  Employee,
  EmployeePerformance,
  EmployeeSchedule,
  EmployeeService,
  TenantAppointment,
} from './contracts';

type CreateEmployeeRequest = {
  email: string;
  title: string;
};

type CreateScheduleRequest = {
  employeeId: string;
  workDate: string;
  startsAt: string;
  endsAt: string;
  notes?: string;
};

type AddServiceRequest = {
  employeeId: string;
  serviceName: string;
  durationInMinutes: number;
  bufferInMinutes: number;
  price: number;
};

type ApproveServiceRequest = {
  durationInMinutes: number;
  bufferInMinutes: number;
  price: number;
};

export const ownerApi = {
  getAppointmentsPage: (cursor: string | undefined, signal?: AbortSignal) =>
    authenticatedRequest<CursorPage<TenantAppointment>>('/api/v1/dashboard/appointments/page', { query: { cursor, pageSize: 30 }, signal }),
  getProfile: (signal?: AbortSignal) =>
    authenticatedRequest<BusinessProfile>('/api/business/profile', { signal }),

  updateOpeningHours: (days: BusinessOpeningHourInput[]) =>
    authenticatedRequest<void>('/api/business/opening-hours', {
      body: { days },
      method: 'PUT',
    }),

  getAppointments: (signal?: AbortSignal) =>
    authenticatedRequest<TenantAppointment[]>('/api/dashboard/appointments', {
      signal,
    }),

  transitionAppointment: (
    appointmentId: string,
    action: AppointmentLifecycleAction,
    reason?: string,
  ) =>
    authenticatedRequest<TenantAppointment>(
      `/api/appointment-lifecycle/${appointmentId}/transition`,
      {
        body: { action, ...(reason ? { reason } : {}) },
        method: 'PUT',
      },
    ),

  getStats: (startDate: string, endDate: string, signal?: AbortSignal) =>
    authenticatedRequest<DashboardStats>('/api/analytics/stats', {
      query: { endDate, startDate },
      signal,
    }),

  getPerformance: (startDate: string, endDate: string, signal?: AbortSignal) =>
    authenticatedRequest<EmployeePerformance[]>('/api/analytics/performance', {
      query: { endDate, startDate },
      signal,
    }),

  getEmployees: (signal?: AbortSignal) =>
    authenticatedRequest<Employee[]>('/api/employee', { signal }),

  createEmployee: (request: CreateEmployeeRequest) =>
    authenticatedRequest<{ invitationId: string }>('/api/employee-invitations', {
      body: request,
      method: 'POST',
    }),

  updateEmployee: (employeeId: string, request: CreateEmployeeRequest) =>
    authenticatedRequest<ApiMessage>(`/api/employee/${employeeId}`, {
      body: request,
      method: 'PUT',
    }),

  deleteEmployee: (employeeId: string) =>
    authenticatedRequest<ApiMessage>(`/api/employee/${employeeId}`, {
      method: 'DELETE',
    }),

  getSchedules: (employeeId: string, signal?: AbortSignal) =>
    authenticatedRequest<EmployeeSchedule[]>(
      `/api/employee-schedules/employee/${employeeId}`,
      { signal },
    ),

  createSchedule: (request: CreateScheduleRequest) =>
    authenticatedRequest<ApiMessage & { scheduleId: string }>(
      '/api/employee-schedules',
      { body: request, method: 'POST' },
    ),

  deleteSchedule: (scheduleId: string) =>
    authenticatedRequest<ApiMessage>(`/api/employee-schedules/${scheduleId}`, {
      method: 'DELETE',
    }),

  getServices: (employeeId: string, signal?: AbortSignal) =>
    authenticatedRequest<EmployeeService[]>(
      `/api/employeeservice/employee/${employeeId}`,
      { signal },
    ),

  addService: (request: AddServiceRequest) =>
    authenticatedRequest<ApiMessage & { serviceId: string }>('/api/employeeservice', {
      body: request,
      method: 'POST',
    }),

  approveService: (serviceId: string, request: ApproveServiceRequest) =>
    authenticatedRequest<ApiMessage>(`/api/employeeservice/${serviceId}/approval`, {
      body: request,
      method: 'PUT',
    }),

  rejectService: (serviceId: string, reason: string) =>
    authenticatedRequest<ApiMessage>(`/api/employeeservice/${serviceId}/rejection`, {
      body: { reason },
      method: 'PUT',
    }),

  deleteService: (serviceId: string) =>
    authenticatedRequest<ApiMessage>(`/api/employeeservice/${serviceId}`, {
      method: 'DELETE',
    }),

  getAttendanceQr: (signal?: AbortSignal) =>
    authenticatedRequest<AttendanceQrCode>('/api/attendance/qr', { signal }),

  getAttendanceShifts: (date?: string, signal?: AbortSignal) =>
    authenticatedRequest<AttendanceShift[]>('/api/attendance/shifts', {
      query: { date },
      signal,
    }),
};
