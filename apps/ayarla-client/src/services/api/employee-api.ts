import { authenticatedRequest } from './authenticated-api';
import type {
  ApiMessage,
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
  getProfile: () =>
    authenticatedRequest<EmployeeProfile>('/api/employee-portal/me'),

  getAppointments: (date: string) =>
    authenticatedRequest<TenantAppointment[]>('/api/employee-portal/appointments', {
      query: { date },
    }),

  getServices: () =>
    authenticatedRequest<EmployeeService[]>('/api/employee-portal/services'),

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

  getShifts: (date?: string) =>
    authenticatedRequest<AttendanceShift[]>('/api/attendance/me/shifts', {
      query: { date },
    }),
};
