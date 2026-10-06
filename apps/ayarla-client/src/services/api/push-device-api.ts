import { authenticatedRequest } from './authenticated-api';
import type { RegisterPushDeviceRequest } from './contracts';

export const pushDeviceApi = {
  register: (request: RegisterPushDeviceRequest, signal?: AbortSignal) =>
    authenticatedRequest<void>('/api/push-devices', {
      body: request,
      method: 'POST',
      signal,
    }),

  unregister: (deviceInstallationId: string) =>
    authenticatedRequest<void>(
      `/api/push-devices/${encodeURIComponent(deviceInstallationId)}`,
      { method: 'DELETE' },
    ),
};
