import * as Notifications from 'expo-notifications';
import { Platform } from 'react-native';

import {
  AppointmentReminderType,
  type AppointmentReminderNotification,
} from '@/services/api/contracts';
import { formatDateTime } from '@/utils/formatters';

export type DeviceNotificationPermission = 'denied' | 'granted' | 'unsupported';

let configured = false;

async function configureNotifications() {
  if (configured) return;
  configured = true;
  Notifications.setNotificationHandler({
    handleNotification: async () => ({
      shouldPlaySound: true,
      shouldSetBadge: false,
      shouldShowBanner: true,
      shouldShowList: true,
    }),
  });
  if (Platform.OS === 'android') {
    await Notifications.setNotificationChannelAsync('appointments', {
      importance: Notifications.AndroidImportance.HIGH,
      name: 'Randevu hatırlatmaları',
      sound: 'default',
    });
  }
}

export async function getDeviceNotificationPermission(): Promise<DeviceNotificationPermission> {
  await configureNotifications();
  const permission = await Notifications.getPermissionsAsync();
  return permission.granted ? 'granted' : 'denied';
}

export async function requestDeviceNotificationPermission(): Promise<DeviceNotificationPermission> {
  await configureNotifications();
  const permission = await Notifications.requestPermissionsAsync();
  return permission.granted ? 'granted' : 'denied';
}

export async function presentAppointmentReminder(
  reminder: AppointmentReminderNotification,
) {
  if ((await getDeviceNotificationPermission()) !== 'granted') return;
  const timing =
    reminder.type === AppointmentReminderType.OneDayBefore ? 'yarın' : '2 saat içinde';
  await Notifications.scheduleNotificationAsync({
    content: {
      body: `${reminder.businessName} randevun ${timing}. ${formatDateTime(reminder.appointmentStartAtUtc)}`,
      data: {
        appointmentId: reminder.appointmentId,
        businessId: reminder.businessId,
        reminderId: reminder.reminderId,
      },
      sound: 'default',
      title: 'Randevu hatırlatması',
    },
    trigger: null,
  });
}
