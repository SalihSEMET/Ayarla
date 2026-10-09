import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react-native';

import { ApiError } from '@/services/api/api-client';
import { QueueEntryStatus, QueuePeriod, type StaffQueueEntry } from '@/services/api/contracts';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';

import { QueueOperationsPanel } from '../queue-operations-panel';

const mockScope = { mode: 'owner', sessionEpoch: 1, tenantId: 'tenant-a', userId: 'user-a' } as const;

jest.mock('@/services/query/use-session-query-scope', () => ({
  useSessionQueryScope: () => mockScope,
}));
jest.mock('@/services/api/queue-api', () => ({
  queueApi: {
    getStaffEntries: jest.fn(), callNext: jest.fn(), startService: jest.fn(),
    completeService: jest.fn(), recall: jest.fn(), markNoShow: jest.fn(), returnToQueue: jest.fn(),
  },
}));

const api = jest.mocked(queueApi);
const queryClients: QueryClient[] = [];
const entry: StaffQueueEntry = {
  id: 'entry-a', employeeId: 'employee-a', employeeName: 'Kerem',
  employeeServiceId: 'service-a', serviceName: 'Saç kesimi', customerId: 'customer-a',
  customerName: 'Salih', queueDate: '2026-10-05', period: QueuePeriod.Daily,
  queueNumber: 1, status: QueueEntryStatus.Called,
  joinedAtUtc: '2026-10-05T08:00:00Z', waitingSinceUtc: '2026-10-05T08:00:00Z',
  windowEndsAtUtc: '2026-10-05T15:00:00Z', calledAtUtc: '2026-10-05T09:00:00Z',
  calledExpiresAtUtc: '2026-10-05T09:05:00Z', serviceStartedAtUtc: null,
  completedAtUtc: null, expiredAtUtc: null, noShowAtUtc: null,
  canStart: true, canComplete: false, canRecall: true, canMarkNoShow: true, canReturnToQueue: true,
};

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { retry: false, gcTime: Infinity } } });
  queryClients.push(client);
  return { client, view: render(<QueryClientProvider client={client}><QueueOperationsPanel /></QueryClientProvider>) };
}

describe('QueueOperationsPanel', () => {
  beforeAll(() => { notifyManager.setScheduler((callback) => { queueMicrotask(callback); }); });
  afterAll(() => { notifyManager.setScheduler((callback) => { setTimeout(callback, 0); }); });
  afterEach(async () => {
    await cleanup();
    queryClients.splice(0).forEach((client) => client.clear());
  });
  beforeEach(() => {
    jest.clearAllMocks();
    api.getStaffEntries.mockResolvedValue([entry]);
    api.recall.mockResolvedValue(entry);
    api.markNoShow.mockResolvedValue({ ...entry, status: QueueEntryStatus.NoShow });
    api.returnToQueue.mockResolvedValue({ ...entry, status: QueueEntryStatus.Waiting });
  });

  it.each([
    ['Tekrar çağır', 'recall'],
    ['Gelmedi', 'markNoShow'],
    ['Sıranın sonuna al', 'returnToQueue'],
  ] as const)('performs the permitted %s operation on the called customer', async (label, action) => {
    const { view } = renderPanel();
    const rendered = await view;

    await fireEvent.press(await rendered.findByRole('button', { name: label }));
    await waitFor(() => expect(api[action]).toHaveBeenCalledWith('entry-a'));
    await waitFor(() => expect(rendered.getByRole('button', { name: label })).toBeEnabled());
    expect(rendered.getByText(/Çağrıya geliş için son zaman:/)).toBeTruthy();
    expect(api.getStaffEntries.mock.calls[0]?.[1]).toBeInstanceOf(AbortSignal);
  });

  it('hides actions when server permissions deny them', async () => {
    api.getStaffEntries.mockResolvedValue([{ ...entry, canStart: false, canRecall: false, canMarkNoShow: false, canReturnToQueue: false }]);
    const { view } = renderPanel();
    const rendered = await view;
    await rendered.findByText('Salih');

    ['Hizmeti başlat', 'Tekrar çağır', 'Gelmedi', 'Sıranın sonuna al'].forEach((name) => {
      expect(rendered.queryByRole('button', { name })).toBeNull();
    });
  });

  it('disables calling a waiting service while its employee has another called service', async () => {
    api.getStaffEntries.mockResolvedValue([
      entry,
      { ...entry, id: 'other-entry', employeeServiceId: 'service-b', serviceName: 'Sakal kesimi', status: QueueEntryStatus.Waiting },
    ]);
    const { view } = renderPanel();
    const rendered = await view;
    const call = await rendered.findByRole('button', { name: 'Çalışan başka hizmette' });

    expect(call).toBeDisabled();
    await fireEvent.press(call);
    expect(api.callNext).not.toHaveBeenCalled();
  });

  it('refreshes the exact session-scoped staff query after a stale operation', async () => {
    api.recall.mockRejectedValueOnce(new ApiError(409, 'Çağrı süresi doldu.'));
    const { client, view } = renderPanel();
    const invalidate = jest.spyOn(client, 'invalidateQueries');
    const rendered = await view;
    await fireEvent.press(await rendered.findByRole('button', { name: 'Tekrar çağır' }));

    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({
      exact: true,
      queryKey: queryKeys.queue.staffEntries.byDate(mockScope, 'today'),
      refetchType: 'active',
    }));
    expect(await rendered.findByText('Çağrı süresi doldu.')).toBeTruthy();
  });

  it('distinguishes closed period entries from missed calls in staff history', async () => {
    api.getStaffEntries.mockResolvedValue([
      { ...entry, id: 'expired', status: QueueEntryStatus.Expired },
      { ...entry, id: 'missed', status: QueueEntryStatus.NoShow },
    ]);
    const { view } = renderPanel();
    const rendered = await view;
    await rendered.findByText('Sıra dönemi sona erdi');

    expect(rendered.getByText('Çağrıya gelmedi')).toBeTruthy();
    expect(rendered.queryByRole('button', { name: 'Tekrar çağır' })).toBeNull();
  });
});
