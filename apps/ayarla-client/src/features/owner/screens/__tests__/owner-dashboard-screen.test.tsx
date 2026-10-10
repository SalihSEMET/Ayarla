import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render } from '@testing-library/react-native';

import { ApiError } from '@/services/api/api-client';
import { AppointmentStatus, AppointmentStatusReason } from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';

import { OwnerDashboardScreen } from '../owner-dashboard-screen';

jest.mock('@/components/ui/app-screen', () => ({ AppScreen: ({ children }: { children: React.ReactNode }) => children }));
jest.mock('@/components/ui/app-date-time-field', () => ({ AppDateTimeField: () => null }));
jest.mock('@/features/queue/components/queue-operations-panel', () => ({ QueueOperationsPanel: () => null }));
jest.mock('@/features/owner/components/business-publication-status', () => ({ BusinessPublicationStatus: () => null }));
jest.mock('expo-router', () => ({ useRouter: () => ({ navigate: jest.fn() }) }));
jest.mock('@/hooks/use-business-date', () => ({
  useBusinessDate: (offset?: number) => [offset ? '2026-09-08' : '2026-10-07', jest.fn(), 'Europe/Istanbul'],
}));
jest.mock('@/services/query/use-session-query-scope', () => ({
  useSessionQueryScope: () => ({ mode: 'owner', sessionEpoch: 1, tenantId: 'tenant-a', userId: 'owner-a' }),
}));
jest.mock('@/services/api/owner-api', () => ({ ownerApi: {
  getStats: jest.fn(), getPerformance: jest.fn(), getAppointmentsPage: jest.fn(), transitionAppointment: jest.fn(),
} }));
const api = jest.mocked(ownerApi);
const clients: QueryClient[] = [];

async function mount() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  clients.push(client);
  return render(<QueryClientProvider client={client}><OwnerDashboardScreen /></QueryClientProvider>);
}

describe('owner dashboard response presentation', () => {
  beforeAll(() => notifyManager.setScheduler(callback => queueMicrotask(callback)));
  afterAll(() => notifyManager.setScheduler(callback => setTimeout(callback, 0)));
  afterEach(async () => {
    await cleanup();
    clients.splice(0).forEach(client => client.clear());
  });
  beforeEach(() => {
    jest.resetAllMocks();
    api.getStats.mockResolvedValue({ totalAppointments: 3, completedAppointments: 2, canceledAppointments: 1, totalRevenue: 900 });
    api.getPerformance.mockResolvedValue([{ employeeName: 'HTTP test specialist', appointmentCount: 3, revenueGenerated: 900 }]);
    api.getAppointmentsPage.mockResolvedValue({ items: [{
      id: 'appointment-a', customerName: 'HTTP test customer', employeeName: 'HTTP test specialist', serviceName: 'HTTP test service',
      startAtUtc: '2026-09-25T08:00:00Z', endAtUtc: '2026-09-25T08:30:00Z', timeZoneId: 'Europe/Istanbul',
      status: AppointmentStatus.Completed, statusReason: AppointmentStatusReason.ServiceCompleted, statusReasonNote: null,
      statusChangedAtUtc: '2026-09-25T08:30:00Z', approvalDeadlineAtUtc: '2026-09-24T08:00:00Z',
      cancelUntilUtc: '2026-09-25T06:00:00Z', totalPrice: 900, customerNote: null, allowedActions: [],
    }], nextCursor: null, hasMore: false });
  });

  it('renders metrics, employee performance and appointment fields from the API contract', async () => {
    const view = await mount();
    expect(await view.findByText('HTTP test customer')).toBeTruthy();
    expect(view.getByText('HTTP test specialist')).toBeTruthy();
    expect(view.getByText('HTTP test service · HTTP test specialist')).toBeTruthy();
    expect(view.getByText('3 randevu')).toBeTruthy();
    expect(view.getByText('Toplam gelir')).toBeTruthy();
    expect(view.getByText('Tamamlanan')).toBeTruthy();
    expect(api.getStats).toHaveBeenCalledWith('2026-09-08', '2026-10-07', expect.any(AbortSignal));
    expect(view.queryByText('Bir şeyler ters gitti')).toBeNull();
  });

  it('explains a failed performance request and recovers when retry returns data', async () => {
    api.getPerformance.mockRejectedValueOnce(new ApiError(403, 'Performans verisine erişilemedi.'));
    const view = await mount();
    expect(await view.findByText('Performans verisine erişilemedi.')).toBeTruthy();
    await fireEvent.press(view.getByRole('button', { name: 'Tekrar dene' }));
    expect(await view.findByText('HTTP test specialist')).toBeTruthy();
    expect(view.queryByText('Performans verisine erişilemedi.')).toBeNull();
    expect(api.getPerformance).toHaveBeenCalledTimes(2);
  });
});
