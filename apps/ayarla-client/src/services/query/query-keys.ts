import type { BusinessSearchRequest } from '@/services/api/contracts';
import type { SessionMode } from '@/services/session/session-routing';

export type SessionQueryScope = Readonly<{
  mode: SessionMode;
  sessionEpoch: number;
  tenantId: string | null;
  userId: string;
}>;

export type SessionQueryIdentity = Omit<SessionQueryScope, 'sessionEpoch'>;

export type DiscoveryQueryFilters = Readonly<{
  coordinates: Readonly<{
    latitude: number;
    longitude: number;
  }> | null;
  openNow: boolean;
  page: number;
  search: string;
}>;

export function hasSessionQueryBoundaryChanged(
  current: SessionQueryIdentity | null,
  next: SessionQueryIdentity | null,
) {
  if (current === null || next === null) return current !== next;

  return (
    current.mode !== next.mode ||
    current.tenantId !== next.tenantId ||
    current.userId !== next.userId
  );
}

export function getNextSessionEpoch(
  currentEpoch: number,
  current: SessionQueryIdentity | null,
  next: SessionQueryIdentity | null,
) {
  return hasSessionQueryBoundaryChanged(current, next)
    ? currentEpoch + 1
    : currentEpoch;
}

const sessionScope = (scope: SessionQueryScope) =>
  [
    'session',
    scope.sessionEpoch,
    scope.userId,
    scope.tenantId,
    scope.mode,
  ] as const;

const ownerRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'owner'] as const;
const employeeRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'employee'] as const;
const customerRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'customer'] as const;
const chatRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'chat'] as const;
const queueRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'queue'] as const;
const adminRoot = (scope: SessionQueryScope) =>
  [...sessionScope(scope), 'admin'] as const;

export const queryKeys = {
  marketplace: {
    all: (scope: SessionQueryScope) => [...sessionScope(scope), 'marketplace'] as const,
    library: (scope: SessionQueryScope) => [...sessionScope(scope), 'marketplace', 'library'] as const,
    favorites: (scope: SessionQueryScope, filters: BusinessSearchRequest) =>
      [...sessionScope(scope), 'marketplace', 'favorites', filters] as const,
    profile: (scope: SessionQueryScope) => [...sessionScope(scope), 'marketplace', 'profile'] as const,
  },
  operations: {
    all: (scope: SessionQueryScope) => [...sessionScope(scope), 'operations'] as const,
    resource: (scope: SessionQueryScope, name: string, ...filters: (string | number | null)[]) =>
      [...sessionScope(scope), 'operations', name, ...filters] as const,
  },
  trust: {
    all: (scope: SessionQueryScope) => [...sessionScope(scope), 'trust'] as const,
    invitations: (scope: SessionQueryScope, owner: boolean, token?: string) => [...sessionScope(scope), 'trust', 'invitations', owner, token ?? 'inbox'] as const,
    reports: (scope: SessionQueryScope, admin: boolean) => [...sessionScope(scope), 'trust', 'reports', admin] as const,
    blocks: (scope: SessionQueryScope) => [...sessionScope(scope), 'trust', 'blocks'] as const,
    business: (scope: SessionQueryScope) => [...sessionScope(scope), 'trust', 'business'] as const,
  },
  security: {
    all: (scope: SessionQueryScope) => [...sessionScope(scope), 'account-security'] as const,
    profile: (scope: SessionQueryScope) => [...sessionScope(scope), 'account-security', 'profile'] as const,
    sessions: (scope: SessionQueryScope) => [...sessionScope(scope), 'account-security', 'sessions'] as const,
  },
  inbox: {
    all: (scope: SessionQueryScope) => [...sessionScope(scope), 'inbox'] as const,
    list: (scope: SessionQueryScope) => [...sessionScope(scope), 'inbox', 'list'] as const,
    unread: (scope: SessionQueryScope) => [...sessionScope(scope), 'inbox', 'unread'] as const,
    preferences: (scope: SessionQueryScope) => [...sessionScope(scope), 'inbox', 'preferences'] as const,
  },
  admin: {
    all: adminRoot,
    businesses: (scope: SessionQueryScope) =>
      [...adminRoot(scope), 'businesses'] as const,
    summary: (scope: SessionQueryScope) =>
      [...adminRoot(scope), 'summary'] as const,
  },
  chat: {
    all: chatRoot,
    conversations: (scope: SessionQueryScope) =>
      [...chatRoot(scope), 'conversations'] as const,
    messages: (scope: SessionQueryScope, conversationId: string) =>
      [...chatRoot(scope), 'messages', conversationId] as const,
    timeline: (scope: SessionQueryScope, conversationId: string) =>
      [...chatRoot(scope), 'messages', conversationId, 'timeline'] as const,
  },
  customer: {
    all: customerRoot,
    appointments: (scope: SessionQueryScope) =>
      [...customerRoot(scope), 'appointments'] as const,
    discovery: {
      all: (scope: SessionQueryScope) =>
        [...customerRoot(scope), 'discovery'] as const,
      search: (scope: SessionQueryScope, filters: DiscoveryQueryFilters) =>
        [...customerRoot(scope), 'discovery', filters] as const,
    },
    queues: (scope: SessionQueryScope) =>
      [...customerRoot(scope), 'queues'] as const,
    reminders: (scope: SessionQueryScope) =>
      [...customerRoot(scope), 'reminders'] as const,
  },
  device: {
    notificationPermission: ['device', 'notification-permission'] as const,
  },
  employee: {
    all: employeeRoot,
    appointments: {
      all: (scope: SessionQueryScope) =>
        [...employeeRoot(scope), 'appointments'] as const,
      byDate: (scope: SessionQueryScope, date: string) =>
        [...employeeRoot(scope), 'appointments', date] as const,
    },
    profile: (scope: SessionQueryScope) =>
      [...employeeRoot(scope), 'profile'] as const,
    services: (scope: SessionQueryScope) =>
      [...employeeRoot(scope), 'services'] as const,
    shifts: {
      all: (scope: SessionQueryScope) =>
        [...employeeRoot(scope), 'shifts'] as const,
      byDate: (scope: SessionQueryScope, date: string) =>
        [...employeeRoot(scope), 'shifts', date] as const,
    },
  },
  owner: {
    all: ownerRoot,
    appointments: (scope: SessionQueryScope) =>
      [...ownerRoot(scope), 'appointments'] as const,
    attendanceQr: (scope: SessionQueryScope) =>
      [...ownerRoot(scope), 'attendance-qr'] as const,
    attendanceShifts: {
      all: (scope: SessionQueryScope) =>
        [...ownerRoot(scope), 'attendance-shifts'] as const,
      byDate: (scope: SessionQueryScope, date: string) =>
        [...ownerRoot(scope), 'attendance-shifts', date] as const,
    },
    employees: (scope: SessionQueryScope) =>
      [...ownerRoot(scope), 'employees'] as const,
    performance: {
      all: (scope: SessionQueryScope) =>
        [...ownerRoot(scope), 'performance'] as const,
      range: (scope: SessionQueryScope, startDate: string, endDate: string) =>
        [...ownerRoot(scope), 'performance', startDate, endDate] as const,
    },
    profile: (scope: SessionQueryScope) =>
      [...ownerRoot(scope), 'profile'] as const,
    schedules: {
      all: (scope: SessionQueryScope) =>
        [...ownerRoot(scope), 'schedules'] as const,
      byEmployee: (scope: SessionQueryScope, employeeId: string | null) =>
        [...ownerRoot(scope), 'schedules', employeeId] as const,
    },
    services: {
      all: (scope: SessionQueryScope) =>
        [...ownerRoot(scope), 'services'] as const,
      byEmployee: (scope: SessionQueryScope, employeeId: string | null) =>
        [...ownerRoot(scope), 'services', employeeId] as const,
    },
    stats: {
      all: (scope: SessionQueryScope) =>
        [...ownerRoot(scope), 'stats'] as const,
      range: (scope: SessionQueryScope, startDate: string, endDate: string) =>
        [...ownerRoot(scope), 'stats', startDate, endDate] as const,
    },
  },
  public: {
    business: {
      all: ['public', 'business'] as const,
      detail: (businessId: string) =>
        ['public', 'business', businessId] as const,
      reviews: (businessId: string) =>
        ['public', 'business', businessId, 'reviews'] as const,
    },
    queueAvailability: (businessId: string, serviceId: string) =>
      ['public', 'queue', 'availability', businessId, serviceId] as const,
    slots: (
      businessId: string,
      employeeId: string,
      serviceId: string,
      date: string | undefined,
    ) =>
      [
        'public',
        'slots',
        businessId,
        employeeId,
        serviceId,
        date,
      ] as const,
  },
  queue: {
    all: queueRoot,
    policy: {
      all: (scope: SessionQueryScope) =>
        [...queueRoot(scope), 'policy'] as const,
      byService: (scope: SessionQueryScope, employeeServiceId: string) =>
        [...queueRoot(scope), 'policy', employeeServiceId] as const,
    },
    staffEntries: {
      all: (scope: SessionQueryScope) =>
        [...queueRoot(scope), 'staff-entries'] as const,
      byDate: (scope: SessionQueryScope, date: string) =>
        [...queueRoot(scope), 'staff-entries', date] as const,
    },
  },
  session: {
    all: ['session'] as const,
    scope: sessionScope,
  },
} as const;
