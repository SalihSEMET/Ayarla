import { authenticatedRequest } from './authenticated-api';
import type { RegisterPushDeviceRequest } from './contracts';

export const pushDeviceApi = {
  register: (request: RegisterPushDeviceRequest) =>
    authenticatedRequest<void>('/api/push-devices', {
      body: request,
      method: 'POST',
    }),

  unregister: (deviceInstallationId: string) =>
    authenticatedRequest<void>(
      `/api/push-devices/${encodeURIComponent(deviceInstallationId)}`,
      { method: 'DELETE' },
    ),
};
