import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
  AppointmentStatus,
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
  getProfile: () =>
    authenticatedRequest<BusinessProfile>('/api/business/profile'),

  updateOpeningHours: (days: BusinessOpeningHourInput[]) =>
    authenticatedRequest<void>('/api/business/opening-hours', {
      body: { days },
      method: 'PUT',
    }),

  getAppointments: () =>
    authenticatedRequest<TenantAppointment[]>('/api/dashboard/appointments'),

  updateAppointmentStatus: (appointmentId: string, newStatus: AppointmentStatus) =>
    authenticatedRequest<ApiMessage>(
      `/api/dashboard/appointments/${appointmentId}/status`,
      { body: { newStatus }, method: 'PUT' },
    ),

  getStats: (startDate: string, endDate: string) =>
    authenticatedRequest<DashboardStats>('/api/analytics/stats', {
      query: { endDate, startDate },
    }),

  getPerformance: (startDate: string, endDate: string) =>
    authenticatedRequest<EmployeePerformance[]>('/api/analytics/performance', {
      query: { endDate, startDate },
    }),

  getEmployees: () => authenticatedRequest<Employee[]>('/api/employee'),

  createEmployee: (request: CreateEmployeeRequest) =>
    authenticatedRequest<ApiMessage & { employeeId: string }>('/api/employee', {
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

  getSchedules: (employeeId: string) =>
    authenticatedRequest<EmployeeSchedule[]>(
      `/api/employee-schedules/employee/${employeeId}`,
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

  getServices: (employeeId: string) =>
    authenticatedRequest<EmployeeService[]>(
      `/api/employeeservice/employee/${employeeId}`,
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

  getAttendanceQr: () =>
    authenticatedRequest<AttendanceQrCode>('/api/attendance/qr'),

  getAttendanceShifts: (date?: string) =>
    authenticatedRequest<AttendanceShift[]>('/api/attendance/shifts', {
      query: { date },
    }),
};
