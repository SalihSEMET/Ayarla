import { randomUUID } from 'expo-crypto';

import { apiRequest } from '../api-client';
import { authApi } from '../auth-api';

jest.mock('expo-crypto', () => ({
  randomUUID: jest.fn(),
}));
jest.mock('../api-client', () => ({
  apiRequest: jest.fn(),
}));

const apiRequestMock = jest.mocked(apiRequest);
const randomUUIDMock = jest.mocked(randomUUID);

describe('authApi.refresh', () => {
  beforeEach(() => {
    apiRequestMock.mockReset();
    randomUUIDMock.mockReset();
    apiRequestMock.mockResolvedValue({} as never);
  });

  it('sends the stable refresh attempt supplied by the coordinator', async () => {
    await authApi.refresh('refresh-token', '019cba83-5d7a-7000-8000-000000000001');

    expect(randomUUIDMock).not.toHaveBeenCalled();
    expect(apiRequestMock).toHaveBeenCalledWith('/api/auth/refresh', {
      body: {
        refreshAttemptId: '019cba83-5d7a-7000-8000-000000000001',
        refreshToken: 'refresh-token',
      },
      method: 'POST',
    });
  });

  it('creates an attempt ID for legacy callers that do not supply one', async () => {
    randomUUIDMock.mockReturnValue('019cba83-5d7a-7000-8000-000000000002');

    await authApi.refresh('refresh-token');

    expect(apiRequestMock).toHaveBeenCalledWith('/api/auth/refresh', {
      body: {
        refreshAttemptId: '019cba83-5d7a-7000-8000-000000000002',
        refreshToken: 'refresh-token',
      },
      method: 'POST',
    });
  });
});
