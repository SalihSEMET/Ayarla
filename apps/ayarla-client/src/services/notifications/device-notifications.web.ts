import type { AppointmentReminderNotification } from '@/services/api/contracts';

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
