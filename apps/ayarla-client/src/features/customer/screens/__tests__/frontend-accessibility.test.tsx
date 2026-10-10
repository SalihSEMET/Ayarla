import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, waitFor } from '@testing-library/react-native';

import { ApiError } from '@/services/api/api-client';
import { AppointmentStatus, AppointmentStatusReason, type CustomerAppointment } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';

import { BusinessDetailScreen } from '../business-detail-screen';
import { CreateReviewScreen } from '../create-review-screen';
import { DiscoveryScreen } from '../discovery-screen';

const mockScope = { mode: 'customer', sessionEpoch: 1, tenantId: null, userId: 'customer-a' } as const;
const mockRouter = { back: jest.fn(), canGoBack: jest.fn(), navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('@/services/query/use-session-query-scope', () => ({ useSessionQueryScope: () => mockScope, useOptionalSessionQueryScope: () => mockScope, isCurrentSessionQueryScope: () => true }));
jest.mock('@/features/marketplace/components/profile-extras', () => ({ ProfileExtras: () => null }));
jest.mock('@/features/marketplace/components/business-map', () => ({ BusinessMap: () => null }));
jest.mock('@/services/api/marketplace-api', () => ({ marketplaceApi: { catalog: async () => ({ categories: [], amenities: [] }) }, mediaUrl: () => undefined }));
jest.mock('expo-router', () => ({
  useLocalSearchParams: () => ({ appointmentId: 'appointment-a', businessId: 'business-a' }),
  useRouter: () => mockRouter,
}));
jest.mock('@/components/ui/app-screen', () => ({ AppScreen: ({ children }: { children: React.ReactNode }) => children }));
jest.mock('@/services/api/customer-api', () => ({ customerApi: {
  getAppointments: jest.fn(), createReview: jest.fn(), searchBusinesses: jest.fn(), getBusiness: jest.fn(), getReviewsPage: jest.fn(),
} }));
const api = jest.mocked(customerApi);
const clients: QueryClient[] = [];
const appointment: CustomerAppointment = {
  appointmentId: 'appointment-a', businessId: 'business-a', businessName: 'Test Business',
  employeeId: 'employee-a', employeeName: 'Employee', employeeServiceId: 'service-a', serviceName: 'Service',
  startAtUtc: '2030-01-01T08:00:00Z', endAtUtc: '2030-01-01T09:00:00Z', status: AppointmentStatus.Completed,
  statusReason: AppointmentStatusReason.ServiceCompleted, statusReasonNote: null, statusChangedAtUtc: '2030-01-01T09:00:00Z',
  approvalDeadlineAtUtc: '2030-01-01T07:00:00Z', cancelUntilUtc: '2030-01-01T07:00:00Z', allowedActions: [],
  totalPrice: 1000, customerNote: null, canCancel: false, canReview: true, timeZoneId: 'Europe/Istanbul',
};
function mount(screen: React.ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { retry: false, gcTime: Infinity } } });
  clients.push(client);
  return render(<QueryClientProvider client={client}>{screen}</QueryClientProvider>);
}
describe('critical customer accessibility contracts', () => {
  beforeAll(() => notifyManager.setScheduler(callback => queueMicrotask(callback)));
  afterAll(() => notifyManager.setScheduler(callback => setTimeout(callback, 0)));
  afterEach(async () => {
    await cleanup();
    clients.splice(0).forEach(client => client.clear());
  });
  beforeEach(() => {
    jest.resetAllMocks();
    api.getReviewsPage.mockResolvedValue({ items: [], nextCursor: null, hasMore: false });
  });

  it('keeps Back available while business details are loading', async () => {
    api.getBusiness.mockReturnValue(new Promise(() => {}));
    const view = await mount(<BusinessDetailScreen />);
    expect(view.getByText('İşletme hazırlanıyor…')).toBeTruthy();
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.replace).toHaveBeenCalledWith('/discover');
  });

  it('keeps Back available for a missing/unpublished business', async () => {
    api.getBusiness.mockRejectedValue(new ApiError(404, 'İşletme bulunamadı.'));
    const view = await mount(<BusinessDetailScreen />);
    await view.findByText('İşletme bulunamadı.');
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.replace).toHaveBeenCalledWith('/discover');
  });

  it('requires an explicit star choice and exposes the selected rating', async () => {
    api.getAppointments.mockResolvedValue([appointment]);
    api.createReview.mockResolvedValue({ message: 'Saved' });
    const view = await mount(<CreateReviewScreen />);
    const submit = await view.findByRole('button', { name: 'Değerlendirmeyi gönder' });
    expect(submit).toBeDisabled();
    for (let rating = 1; rating <= 5; rating++) {
      expect(view.getByRole('button', { name: `${rating} yıldız` }).props.accessibilityState.selected).toBe(false);
    }
    await fireEvent.press(submit);
    expect(api.createReview).not.toHaveBeenCalled();
    await fireEvent.press(view.getByRole('button', { name: '3 yıldız' }));
    expect(view.getByRole('button', { name: '3 yıldız' }).props.accessibilityState.selected).toBe(true);
    expect(view.getByRole('button', { name: 'Değerlendirmeyi gönder' })).toBeEnabled();
    await fireEvent.press(view.getByRole('button', { name: 'Değerlendirmeyi gönder' }));
    await waitFor(() => expect(api.createReview).toHaveBeenCalledWith({ appointmentId: 'appointment-a', businessId: 'business-a', rating: 3, comment: undefined }));
  });

  it('explains open-now without city/location and never applies that filter', async () => {
    api.searchBusinesses.mockResolvedValue({ items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 });
    const view = await mount(<DiscoveryScreen />);
    await fireEvent.press(view.getByRole('checkbox', { name: 'Şu an açık (şehir veya konum gerekli)' }));
    expect(view.getByText(/filtresi için şehir yaz veya konumunu kullan/)).toBeTruthy();
    await fireEvent.press(view.getByRole('button', { name: 'Ara / filtreleri uygula' }));
    await waitFor(() => expect(api.searchBusinesses).toHaveBeenCalledWith(expect.objectContaining({ openNow: false }), expect.any(AbortSignal)));
  });

  it('offers both accessible booking and queue actions for a queue-enabled service', async () => {
    api.getBusiness.mockResolvedValue({ businessId: 'business-a', businessName: 'Test Business', category: 'Care', city: 'Istanbul', district: 'District',
      neighborhood: 'Neighborhood', street: 'Street', addressDetail: '1', timeZoneId: 'Europe/Istanbul', logoUrl: null, latitude: 0, longitude: 0,
      averageRating: 0, reviewCount: 0, isOpenNow: true, openingHours: [], employees: [{ id: 'employee-a', firstName: 'Test', lastName: 'Employee', title: 'Expert',
        services: [{ id: 'service-a', employeeId: 'employee-a', serviceName: 'Service', durationInMinutes: 30, bufferInMinutes: 0, price: 100, queueEnabled: true }] }] });
    api.getReviewsPage.mockResolvedValue({ items: [], nextCursor: null, hasMore: false });
    const view = await mount(<BusinessDetailScreen />);
    expect(await view.findByRole('button', { name: 'Randevu al' })).toBeEnabled();
    expect(view.getByRole('button', { name: 'Canlı sıraya katıl' })).toBeEnabled();
  });
});
