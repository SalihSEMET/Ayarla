import * as Notifications from 'expo-notifications';
import { Platform } from 'react-native';

import {
  AppointmentReminderType,
  type AppointmentReminderNotification,
} from '@/services/api/contracts';
import {
  APPOINTMENT_NOTIFICATION_CHANNEL_ID,
  createAppointmentNotificationChannel,
} from '@/services/notifications/notification-channel';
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
    await Notifications.setNotificationChannelAsync(
      APPOINTMENT_NOTIFICATION_CHANNEL_ID,
      createAppointmentNotificationChannel(Notifications.AndroidImportance.HIGH),
    );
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
    trigger:
      Platform.OS === 'android'
        ? { channelId: APPOINTMENT_NOTIFICATION_CHANNEL_ID }
        : null,
  });
}
