import { apiRequest } from '../api-client';
import { authenticatedRequest } from '../authenticated-api';
import { queueApi } from '../queue-api';

jest.mock('../authenticated-api', () => ({
  authenticatedRequest: jest.fn(),
}));

jest.mock('../api-client', () => ({ apiRequest: jest.fn() }));

const authenticatedRequestMock = jest.mocked(authenticatedRequest);
const apiRequestMock = jest.mocked(apiRequest);

describe('queueApi', () => {
  beforeEach(() => {
    authenticatedRequestMock.mockReset();
    apiRequestMock.mockReset();
  });

  it('normalizes an empty queue policy response to null', async () => {
    authenticatedRequestMock.mockResolvedValue(undefined);
    const signal = new AbortController().signal;

    await expect(queueApi.getPolicy('service-id', signal)).resolves.toBeNull();
    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      '/api/queue/policy/service-id',
      { signal },
    );
  });

  it('preserves an existing queue policy response', async () => {
    const policy = {
      afternoonQuota: null,
      afternoonStartsAt: null,
      capacityMode: 1,
      dailyQuota: 20,
      employeeId: 'employee-id',
      employeeServiceId: 'service-id',
      employeeName: 'Kerem Semet',
      id: 'policy-id',
      morningQuota: null,
      serviceName: 'Saç Traşı',
    };
    authenticatedRequestMock.mockResolvedValue(policy);

    await expect(queueApi.getPolicy('service-id')).resolves.toBe(policy);
  });

  it.each([
    ['recall', 'recall'],
    ['markNoShow', 'no-show'],
    ['returnToQueue', 'return-to-queue'],
  ] as const)('sends %s to its staff lifecycle endpoint', async (action, route) => {
    const entry = { id: 'entry-id', status: 2 };
    authenticatedRequestMock.mockResolvedValue(entry);

    await expect(queueApi[action]('entry-id')).resolves.toBe(entry);
    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      `/api/queue/staff/entries/entry-id/${route}`,
      { method: 'PUT' },
    );
  });

  it('propagates the abort signal for temporal queue availability', async () => {
    const signal = new AbortController().signal;
    await queueApi.getAvailability('business-id', 'service-id', signal);

    expect(apiRequestMock).toHaveBeenCalledWith('/api/queue/availability', {
      query: { businessId: 'business-id', employeeServiceId: 'service-id' },
      signal,
    });
  });

  it('propagates the abort signal and selected date for staff queue state', async () => {
    const signal = new AbortController().signal;
    await queueApi.getStaffEntries('2026-10-05', signal);

    expect(authenticatedRequestMock).toHaveBeenCalledWith('/api/queue/staff/entries', {
      query: { date: '2026-10-05' },
      signal,
    });
  });
});
