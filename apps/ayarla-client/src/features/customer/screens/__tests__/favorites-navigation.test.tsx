import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react-native';

import { CustomerLibraryScreen } from '@/features/marketplace/screens/customer-library-screen';
import type { PublicBusiness } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { marketplaceApi } from '@/services/api/marketplace-api';
import { getBusinessDeviceLocation } from '@/services/location/business-device-location';
import { queryKeys } from '@/services/query/query-keys';

import { CustomerFavoritesScreen, DiscoveryScreen } from '../discovery-screen';

const mockScope = { mode: 'customer', tenantId: null, userId: 'customer-a', sessionEpoch: 1 } as const;
const mockRouter = { back: jest.fn(), canGoBack: jest.fn(), navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useLocalSearchParams: () => ({}), useRouter: () => mockRouter }));
jest.mock('@/services/session/session-store', () => ({ useSessionStore: (selector: (state: unknown) => unknown) => selector({ status: 'authenticated', sessionEpoch: 1 }) }));
jest.mock('@/services/query/use-session-query-scope', () => ({
  useSessionQueryScope: () => mockScope, useOptionalSessionQueryScope: () => mockScope,
  isCurrentSessionQueryScope: () => true,
}));
jest.mock('@/components/ui/app-screen', () => ({ AppScreen: ({ children }: { children: React.ReactNode }) => children }));
jest.mock('@/features/marketplace/components/business-map', () => ({ BusinessMap: () => null }));
jest.mock('@/services/location/business-device-location', () => ({ getBusinessDeviceLocation: jest.fn() }));
jest.mock('@/services/api/customer-api', () => ({ customerApi: { searchBusinesses: jest.fn() } }));
jest.mock('@/services/api/marketplace-api', () => ({
  marketplaceApi: { catalog: jest.fn(), favorites: jest.fn(), favorite: jest.fn(), library: jest.fn(), deleteSearch: jest.fn(), cancelWaitlist: jest.fn() },
  mediaUrl: () => undefined,
}));
const api = jest.mocked(marketplaceApi);
const clients: QueryClient[] = [];
const business: PublicBusiness = {
  businessId: 'business-a', businessName: 'Test Salon', category: 'Kuaför', city: 'Giresun', district: 'Merkez',
  neighborhood: 'Test', logoUrl: null, latitude: 41, longitude: 29, averageRating: 4.5,
  reviewCount: 10, distanceKilometers: null, isOpenNow: true,
};
function mount(screen: React.ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { retry: false, gcTime: Infinity } } });
  clients.push(client);
  return render(<QueryClientProvider client={client}>{screen}</QueryClientProvider>);
}

describe('favorites and collection navigation', () => {
  beforeAll(() => notifyManager.setScheduler(callback => queueMicrotask(callback)));
  afterAll(() => notifyManager.setScheduler(callback => setTimeout(callback, 0)));
  beforeEach(() => {
    jest.resetAllMocks();
    api.catalog.mockResolvedValue({ categories: [{ id: 'hair', label: 'Kuaför' }], amenities: [] });
    api.favorites.mockResolvedValue({ items: [business], page: 1, pageSize: 12, totalCount: 1, totalPages: 1 });
    api.library.mockResolvedValue({ favorites: [business], recent: [], searches: [], waitlist: [] });
    api.favorite.mockResolvedValue(undefined);
  });
  afterEach(async () => { await cleanup(); clients.splice(0).forEach(client => client.clear()); });

  it('applies detailed filters to private favorite results, not public discovery', async () => {
    const view = await mount(<CustomerFavoritesScreen />);
    await view.findByRole('button', { name: 'Test Salon işletmesini görüntüle' });
    await fireEvent.changeText(view.getByLabelText('İşletme, kategori veya mahalle ara'), 'Salon');
    await fireEvent.changeText(view.getByLabelText('Şehir'), 'Giresun');
    await fireEvent.changeText(view.getByLabelText('İlçe'), 'Merkez');
    await fireEvent.press(view.getByRole('checkbox', { name: 'Şu an açık (şehir veya konum gerekli)' }));
    await fireEvent.press(view.getByRole('button', { name: 'Ara / filtreleri uygula' }));
    await waitFor(() => expect(api.favorites).toHaveBeenLastCalledWith(expect.objectContaining({
      search: 'Salon', city: 'Giresun', district: 'Merkez', openNow: true, page: 1, pageSize: 12,
    }), expect.any(AbortSignal)));
    expect(customerApi.searchBusinesses).not.toHaveBeenCalled();
    expect(getBusinessDeviceLocation).not.toHaveBeenCalled();
    await fireEvent.press(view.getByRole('button', { name: 'Filtreleri temizle' }));
    await waitFor(() => expect(api.favorites).toHaveBeenLastCalledWith({ sort: 1, page: 1, pageSize: 12 }, expect.any(AbortSignal)));
  }, 15000);

  it('refreshes private results and collection state after removing a favorite', async () => {
    const view = await mount(<CustomerFavoritesScreen />);
    const client = clients[0];
    if (!client) throw new Error('Expected a mounted query client.');
    client.setQueryData(queryKeys.marketplace.library(mockScope), { favorites: [business] });
    await view.findByRole('button', { name: 'Test Salon · Favorilerimden çıkar' });
    api.favorites.mockResolvedValue({ items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 });
    await fireEvent.press(view.getByRole('button', { name: 'Test Salon · Favorilerimden çıkar' }));
    await waitFor(() => expect(api.favorite).toHaveBeenCalledWith('business-a', false));
    expect(await view.findByText('Gösterilecek favori işletme yok')).toBeTruthy();
    expect(client.getQueryState(queryKeys.marketplace.library(mockScope))?.isInvalidated).toBe(true);
  });

  it('keeps favorites out of the collection and uses only Back with a panel fallback', async () => {
    mockRouter.canGoBack.mockReturnValue(true);
    const view = await mount(<CustomerLibraryScreen />);
    expect(await view.findByText('Son görüntülenenler')).toBeTruthy();
    expect(view.queryByText('Favorilerim')).toBeNull();
    expect(view.queryByRole('button', { name: 'Keşfet' })).toBeNull();
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.back).toHaveBeenCalledTimes(1);
    mockRouter.canGoBack.mockReturnValue(false);
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.replace).toHaveBeenCalledWith('/customer');
  });

  it('uses public discovery, resets pagination on apply, clears filters and opens the current panel', async () => {
    const search = jest.mocked(customerApi.searchBusinesses);
    search.mockResolvedValue({ items: [business], page: 1, pageSize: 12, totalCount: 13, totalPages: 2 });
    const view = await mount(<DiscoveryScreen />);
    await view.findByRole('button', { name: 'Test Salon işletmesini görüntüle' });
    await fireEvent.press(view.getByRole('button', { name: 'Sonraki' }));
    await waitFor(() => expect(search).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }), expect.any(AbortSignal)));
    await fireEvent.changeText(view.getByLabelText('Şehir'), 'Giresun');
    await fireEvent.press(view.getByRole('button', { name: 'Ara / filtreleri uygula' }));
    await waitFor(() => expect(search).toHaveBeenLastCalledWith(expect.objectContaining({ city: 'Giresun', page: 1 }), expect.any(AbortSignal)));
    await fireEvent.press(view.getByRole('button', { name: 'Filtreleri temizle' }));
    await waitFor(() => expect(search).toHaveBeenLastCalledWith({ sort: 1, page: 1, pageSize: 12 }, expect.any(AbortSignal)));
    await fireEvent.press(view.getByRole('button', { name: 'Sonuçları yenile' }));
    await fireEvent.press(view.getByRole('button', { name: 'Panelim' }));
    expect(mockRouter.push).toHaveBeenCalledWith('/customer');
    expect(api.favorites).not.toHaveBeenCalled();
    expect(getBusinessDeviceLocation).not.toHaveBeenCalled();
  }, 15000);
});
