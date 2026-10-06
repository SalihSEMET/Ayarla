import type {
  AppointmentReminderNotification,
  RegisterPushDeviceRequest,
} from '@/services/api/contracts';

export type DeviceNotificationPermission = 'denied' | 'granted' | 'unsupported';

export async function getDeviceNotificationPermission(): Promise<DeviceNotificationPermission> {
  return 'unsupported';
}

export async function requestDeviceNotificationPermission(): Promise<DeviceNotificationPermission> {
  return 'unsupported';
}

export async function presentAppointmentReminder(
  _reminder: AppointmentReminderNotification,
) {
  // Reminder history remains visible inside the web application.
}

export async function getDevicePushRegistration(): Promise<RegisterPushDeviceRequest | null> {
  return null;
}

export async function getDeviceInstallationId(): Promise<string | null> {
  return null;
}

export function addNotificationResponseListener(_onUrl: (url: string) => void) {
  return () => undefined;
}

export function getInitialNotificationUrl(): string | null {
  return null;
}

export function addPushTokenChangeListener(_onChange: () => void) {
  return () => undefined;
}
