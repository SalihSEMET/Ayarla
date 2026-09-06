import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
  AppointmentLifecycleAction,
  AttendanceScanResult,
  AttendanceShift,
  EmployeeProfile,
  EmployeeService,
  TenantAppointment,
} from './contracts';

export type ProposeServiceRequest = {
  serviceName: string;
  proposedDurationInMinutes: number;
  proposedBufferInMinutes: number;
};

export const employeeApi = {
  getProfile: (signal?: AbortSignal) =>
    authenticatedRequest<EmployeeProfile>('/api/employee-portal/me', { signal }),

  getAppointments: (date: string, signal?: AbortSignal) =>
    authenticatedRequest<TenantAppointment[]>('/api/employee-portal/appointments', {
      query: { date },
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

  getServices: (signal?: AbortSignal) =>
    authenticatedRequest<EmployeeService[]>('/api/employee-portal/services', {
      signal,
    }),

  proposeService: (request: ProposeServiceRequest) =>
    authenticatedRequest<ApiMessage & { serviceId: string }>(
      '/api/employeeservice/proposals',
      { body: request, method: 'POST' },
    ),

  scanAttendance: (token: string) =>
    authenticatedRequest<AttendanceScanResult>('/api/attendance/scan', {
      body: { token },
      method: 'POST',
    }),

  getShifts: (date?: string, signal?: AbortSignal) =>
    authenticatedRequest<AttendanceShift[]>('/api/attendance/me/shifts', {
      query: { date },
      signal,
    }),
};
