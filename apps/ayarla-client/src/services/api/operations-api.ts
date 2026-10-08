import { authenticatedRequest } from './authenticated-api';
import type { AppointmentLifecycleAction, AppointmentStatus, AvailableAppointmentSlot } from './contracts';

export const permission = { calendar: 1, manageCalendar: 2, schedules: 4, finance: 8 } as const;
export type OperationsAccess = { tenantId: string; businessId: string; businessName: string; timeZoneId: string; isOwner: boolean; permissions: number };
export type OperationsEmployee = { id: string; name: string };
export type OperationsService = OperationsEmployee & { durationInMinutes: number };
export type WeeklyDay = { dayOfWeek: number; startsAt: string; endsAt: string };
export type ScheduleTemplate = { id: string; employeeId: string; name: string; days: WeeklyDay[] };
export type DatedSchedule = { date: string; startsAt: string; endsAt: string };
export type AvailabilityException = { id: string; employeeId: string | null; kind: number; startsAt: string; endsAt: string; reason: string };
export type StaffPermission = { employeeId: string; name: string; permissions: number };
export type CalendarAppointment = { id: string; employeeId: string; serviceId: string; customerName: string; employeeName: string; serviceName: string;
  startsAt: string; endsAt: string; status: AppointmentStatus; version: string; canReschedule: boolean; price: number | null; allowedActions: AppointmentLifecycleAction[] };
export type CalendarResult = { timeZoneId: string; appointments: CalendarAppointment[] };
export type CalendarFile = { fileName: string; content: string };
export type RescheduleRequest = { requestId: string; startAt: string; expectedVersion: string; reason: string };
export type WalkInRequest = { requestId: string; employeeId: string; employeeServiceId: string; startAt: string; customerEmail: string; customerNote?: string };
const base = '/api/business-operations';
const appointments = '/api/appointment-operations';
const appointmentBase = (customer: boolean) => customer ? '/api/appointment' : appointments;
const timeOnly = (value: string) => /^\d{2}:\d{2}$/.test(value) ? `${value}:00` : value;

export const operationsApi = {
  access: (signal?: AbortSignal) => authenticatedRequest<OperationsAccess>(`${base}/access`, { signal }),
  employees: (signal?: AbortSignal) => authenticatedRequest<OperationsEmployee[]>(`${base}/employees`, { signal }),
  services: (employee: string, signal?: AbortSignal) => authenticatedRequest<OperationsService[]>(`${base}/services/${employee}`, { signal }),
  templates: (employee: string, signal?: AbortSignal) => authenticatedRequest<ScheduleTemplate[]>(`${base}/templates/${employee}`, { signal }),
  saveTemplate: (body: { employeeId: string; name: string; days: WeeklyDay[] }) => authenticatedRequest<{ id: string }>(`${base}/templates`, { body: { ...body, days: body.days.map(x => ({ ...x, startsAt: timeOnly(x.startsAt), endsAt: timeOnly(x.endsAt) })) }, method: 'POST' }),
  applyTemplate: (body: { templateId: string; fromDate: string; toDate: string; replaceExisting: boolean }) => authenticatedRequest<{ count: number }>(`${base}/templates/apply`, { body, method: 'POST' }),
  copyWeek: (body: { employeeId: string; sourceWeek: string; targetWeek: string; replaceExisting: boolean }) => authenticatedRequest<{ count: number }>(`${base}/schedules/copy-week`, { body, method: 'POST' }),
  schedules: (employee: string, from: string, to: string, signal?: AbortSignal) => authenticatedRequest<DatedSchedule[]>(`${base}/schedules/${employee}`, { query: { from, to }, signal }),
  replaceSchedules: (body: { employeeId: string; fromDate: string; toDate: string; windows: DatedSchedule[] }) => authenticatedRequest<{ count: number }>(`${base}/schedules/bulk`, { body: { ...body, windows: body.windows.map(x => ({ ...x, startsAt: timeOnly(x.startsAt), endsAt: timeOnly(x.endsAt) })) }, method: 'PUT' }),
  exceptions: (start: string, end: string, signal?: AbortSignal) => authenticatedRequest<AvailabilityException[]>(`${base}/exceptions`, { query: { start, end }, signal }),
  addException: (body: Omit<AvailabilityException, 'id'>) => authenticatedRequest<{ id: string }>(`${base}/exceptions`, { body, method: 'POST' }),
  removeException: (id: string) => authenticatedRequest<void>(`${base}/exceptions/${id}`, { method: 'DELETE' }),
  permissions: (signal?: AbortSignal) => authenticatedRequest<StaffPermission[]>(`${base}/permissions`, { signal }),
  setPermissions: (employee: string, permissions: number) => authenticatedRequest<void>(`${base}/permissions/${employee}`, { body: { permissions }, method: 'PUT' }),
  finance: (from: string, to: string, signal?: AbortSignal) => authenticatedRequest<{ appointmentCount: number; completedCount: number; completedRevenue: number }>(`${base}/finance`, { query: { from, to }, signal }),
  calendar: (from: string, to: string, employeeId?: string, status?: number, signal?: AbortSignal) => authenticatedRequest<CalendarResult>(`${appointments}/calendar`, { query: { from, to, employeeId, status }, signal }),
  walkIn: (body: WalkInRequest) => authenticatedRequest<{ appointmentId: string }>(`${appointments}/walk-in`, { body, method: 'POST' }),
  reschedule: (id: string, customer: boolean, body: RescheduleRequest) => authenticatedRequest<void>(`${appointmentBase(customer)}/${id}/reschedule`, { body, method: 'PUT' }),
  moveSlots: (id: string, customer: boolean, date: string, signal?: AbortSignal) => authenticatedRequest<AvailableAppointmentSlot[]>(`${appointmentBase(customer)}/${id}/reschedule-slots`, { query: { date }, signal }),
  calendarFile: (id: string, customer: boolean) => authenticatedRequest<CalendarFile>(`${appointmentBase(customer)}/${id}/calendar-file`),
};
