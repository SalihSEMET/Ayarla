import { authenticatedRequest } from '../authenticated-api';
import { queueApi } from '../queue-api';

jest.mock('../authenticated-api', () => ({
  authenticatedRequest: jest.fn(),
}));

const authenticatedRequestMock = jest.mocked(authenticatedRequest);

describe('queueApi', () => {
  beforeEach(() => {
    authenticatedRequestMock.mockReset();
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
});
