import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render } from '@testing-library/react-native';

import { trustApi } from '@/services/api/trust-api';

import { BusinessPublicationStatus } from '../business-publication-status';

jest.mock('expo-router', () => ({ useRouter: () => ({ push: jest.fn() }) }));
jest.mock('@/services/query/use-session-query-scope', () => ({
  useSessionQueryScope: () => ({ mode: 'owner', tenantId: 'tenant-a', userId: 'owner-a', sessionEpoch: 1 }),
}));
jest.mock('@/services/api/trust-api', () => ({ trustApi: { business: jest.fn() } }));
const clients: QueryClient[] = [];

describe('owner publication status', () => {
  beforeAll(() => notifyManager.setScheduler(callback => queueMicrotask(callback)));
  afterAll(() => notifyManager.setScheduler(callback => setTimeout(callback, 0)));
  afterEach(async () => { await cleanup(); clients.splice(0).forEach(client => client.clear()); });

  it.each(['PendingVerification', 'Rejected', 'Suspended'])('explains why %s is not in discovery', async status => {
    jest.mocked(trustApi.business).mockResolvedValue({ businessId: 'business-a', status, reason: null, appeal: null });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } }); clients.push(client);
    const view = await render(<QueryClientProvider client={client}><BusinessPublicationStatus /></QueryClientProvider>);
    expect(await view.findByText(/24 saat olarak kaydetmek yayın onayı vermez/)).toBeTruthy();
    expect(view.queryByText('Keşfet’te yayında')).toBeNull();
  });

  it('identifies a verified business as published, not pending', async () => {
    jest.mocked(trustApi.business).mockResolvedValue({ businessId: 'business-a', status: 'Verified', reason: null, appeal: null });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } }); clients.push(client);
    const view = await render(<QueryClientProvider client={client}><BusinessPublicationStatus /></QueryClientProvider>);
    expect(await view.findByText('Keşfet’te yayında')).toBeTruthy();
    expect(view.queryByText(/24 saat olarak kaydetmek yayın onayı vermez/)).toBeNull();
  });
});
