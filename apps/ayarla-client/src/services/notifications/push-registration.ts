import { pushDeviceApi } from '@/services/api/push-device-api';

import {
  getDeviceInstallationId,
  getDevicePushRegistration,
} from './device-notifications';

export async function syncCurrentPushDevice() {
  try {
    const registration = await getDevicePushRegistration();
    if (!registration) return false;
    await pushDeviceApi.register(registration);
    return true;
  } catch {
    return false;
  }
}

export async function unregisterCurrentPushDevice() {
  try {
    const installationId = await getDeviceInstallationId();
    if (installationId) await pushDeviceApi.unregister(installationId);
  } catch {
    // Signing out must still succeed when the device is offline.
  }
}
