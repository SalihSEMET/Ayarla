import { adminApi } from '../admin-api';
import { apiRequest } from '../api-client';
import { authenticatedRequest } from '../authenticated-api';
import { customerApi } from '../customer-api';
import { employeeApi } from '../employee-api';
import { marketplaceApi } from '../marketplace-api';
import { ownerApi } from '../owner-api';
import { queueApi } from '../queue-api';

jest.mock('../api-client', () => ({
  apiRequest: jest.fn(),
}));
jest.mock('../authenticated-api', () => ({
  authenticatedRequest: jest.fn(),
}));

const apiRequestMock = jest.mocked(apiRequest);
const authenticatedRequestMock = jest.mocked(authenticatedRequest);

describe('query API cancellation', () => {
  beforeEach(() => {
    apiRequestMock.mockReset();
    authenticatedRequestMock.mockReset();
  });

  it('passes signals through public discovery requests', async () => {
    const signal = new AbortController().signal;

    await customerApi.searchBusinesses({ page: 2, pageSize: 12 }, signal);
    await queueApi.getAvailability('business-id', 'service-id', signal);

    expect(apiRequestMock).toHaveBeenNthCalledWith(
      1,
      '/api/discovery/businesses',
      {
        query: { page: 2, pageSize: 12 },
        signal,
      },
    );
    expect(apiRequestMock).toHaveBeenNthCalledWith(
      2,
      '/api/queue/availability',
      {
        query: {
          businessId: 'business-id',
          employeeServiceId: 'service-id',
        },
        signal,
      },
    );
  });

  it('uses authenticated favorite search with filters and cancellation', async () => {
    const signal = new AbortController().signal;
    const filters = { city: 'Giresun', categoryId: 'hair', minimumRating: 4, page: 2, pageSize: 12 };
    await marketplaceApi.favorites(filters, signal);
    expect(authenticatedRequestMock).toHaveBeenCalledWith('/api/marketplace/favorites', { query: filters, signal });
    expect(apiRequestMock).not.toHaveBeenCalled();
  });

  it('passes signals through authenticated owner and employee requests', async () => {
    const signal = new AbortController().signal;

    await ownerApi.getStats('2026-09-01', '2026-09-30', signal);
    await employeeApi.getAppointments('2026-09-06', signal);

    expect(authenticatedRequestMock).toHaveBeenNthCalledWith(
      1,
      '/api/analytics/stats',
      {
        query: { endDate: '2026-09-30', startDate: '2026-09-01' },
        signal,
      },
    );
    expect(authenticatedRequestMock).toHaveBeenNthCalledWith(
      2,
      '/api/employee-portal/appointments',
      {
        query: { date: '2026-09-06' },
        signal,
      },
    );
  });

  it('passes signals through chat, reminder, and admin requests', async () => {
    const signal = new AbortController().signal;

    await customerApi.getMessages('conversation-id', undefined, signal);
    await customerApi.getReminders(signal);
    await adminApi.getBusinesses(signal);

    expect(authenticatedRequestMock).toHaveBeenNthCalledWith(
      1,
      '/api/chat/conversations/conversation-id/messages',
      { query: { beforeUtc: undefined, beforeMessageId: undefined, pageSize: 50 }, signal },
    );
    expect(authenticatedRequestMock).toHaveBeenNthCalledWith(
      2,
      '/api/notifications/appointment-reminders',
      { signal },
    );
    expect(authenticatedRequestMock).toHaveBeenNthCalledWith(
      3,
      '/api/platform-admin/businesses',
      { signal },
    );
  });
});
