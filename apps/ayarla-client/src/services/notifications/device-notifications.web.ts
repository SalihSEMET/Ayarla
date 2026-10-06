import type {
  AppointmentReminderNotification,
  RegisterPushDeviceRequest,
} from '@/services/api/contracts';
import type { InboxNotification } from '@/services/api/notification-inbox-api';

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

export async function presentInboxNotification(_notification: InboxNotification) {
  // The authenticated inbox and badge provide web presentation.
}
