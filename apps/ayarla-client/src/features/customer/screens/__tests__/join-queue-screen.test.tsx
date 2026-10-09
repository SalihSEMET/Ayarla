import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react-native';

import { ApiError } from '@/services/api/api-client';
import { QueuePeriod, type QueueAvailability } from '@/services/api/contracts';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';

import { JoinQueueScreen } from '../join-queue-screen';

const mockScope = { mode: 'customer', sessionEpoch: 1, tenantId: null, userId: 'customer-a' } as const;

jest.mock('@/services/query/use-session-query-scope', () => ({ useSessionQueryScope: () => mockScope }));
jest.mock('expo-router', () => ({
  useLocalSearchParams: () => ({ businessId: 'business-a', serviceId: 'service-a' }),
  useRouter: () => ({ back: jest.fn(), replace: jest.fn() }),
}));
jest.mock('@/components/ui/app-screen', () => ({
  AppScreen: ({ children }: { children: React.ReactNode }) => children,
}));
jest.mock('@/services/api/queue-api', () => ({
  queueApi: { getAvailability: jest.fn(), join: jest.fn() },
}));

const api = jest.mocked(queueApi);
const queryClients: QueryClient[] = [];
const availability: QueueAvailability = {
  businessId: 'business-a', employeeServiceId: 'service-a', isEnabled: true,
  canJoin: true, unavailableReason: null, windowStartsAtUtc: '2026-10-05T08:00:00Z',
  windowEndsAtUtc: '2026-10-05T15:00:00Z', localDate: '2026-10-05', period: QueuePeriod.Daily,
  capacity: 20, admittedCount: 1, remainingCapacity: 19, estimatedWaitMinutes: 15,
};

function renderJoin() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { retry: false, gcTime: Infinity } } });
  queryClients.push(client);
  return { client, view: render(<QueryClientProvider client={client}><JoinQueueScreen /></QueryClientProvider>) };
}

describe('JoinQueueScreen', () => {
  beforeAll(() => { notifyManager.setScheduler((callback) => { queueMicrotask(callback); }); });
  afterAll(() => { notifyManager.setScheduler((callback) => { setTimeout(callback, 0); }); });
  afterEach(async () => {
    await cleanup();
    queryClients.splice(0).forEach((client) => client.clear());
  });
  beforeEach(() => {
    jest.clearAllMocks();
    api.getAvailability.mockResolvedValue(availability);
  });

  it.each([
    ['business-closed', /İşletme şu anda kapalı/],
    ['employee-unavailable', /Çalışan şu anda/],
    ['queue-disabled', /Bu hizmet için canlı sıra etkin değil/],
    ['queue-full', /Bu sıra döneminin kontenjanı doldu/],
  ] as const)('denies joining and explains %s even if capacity remains', async (unavailableReason, message) => {
    api.getAvailability.mockResolvedValue({ ...availability, canJoin: false, unavailableReason });
    const { view } = renderJoin();
    const rendered = await view;
    await rendered.findByText(message);
    const button = rendered.getByRole('button', { name: unavailableReason === 'queue-full' ? 'Bu dönem dolu' : 'Katılım kapalı' });

    expect(button).toBeDisabled();
    await fireEvent.press(button);
    expect(api.join).not.toHaveBeenCalled();
  });

  it('enables joining only while the server permits it and displays the admission period', async () => {
    const { view } = renderJoin();
    const rendered = await view;
    const button = await rendered.findByRole('button', { name: 'Sıraya katıl' });
    await waitFor(() => expect(button).toBeEnabled());
    expect(rendered.getByText(/Katılım dönemi:/)).toBeTruthy();
    expect(api.getAvailability.mock.calls[0]?.[2]).toBeInstanceOf(AbortSignal);
  });

  it('refreshes exact availability and personal queues after the period closes during admission', async () => {
    api.join.mockRejectedValueOnce(new ApiError(409, 'Sıra dönemi kapandı.'));
    const { client, view } = renderJoin();
    const invalidate = jest.spyOn(client, 'invalidateQueries');
    const rendered = await view;
    await fireEvent.press(await rendered.findByRole('button', { name: 'Sıraya katıl' }));

    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({
      exact: true,
      queryKey: queryKeys.public.queueAvailability('business-a', 'service-a'),
      refetchType: 'active',
    }));
    expect(invalidate).toHaveBeenCalledWith({ exact: true, queryKey: queryKeys.customer.queues(mockScope), refetchType: 'active' });
    expect(await rendered.findByText('Sıra dönemi kapandı.')).toBeTruthy();
  });
});
