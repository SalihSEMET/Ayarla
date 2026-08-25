import Constants from 'expo-constants';
import * as Crypto from 'expo-crypto';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';

import {
  AppointmentReminderType,
  type AppointmentReminderNotification,
  PushDevicePlatform,
  type RegisterPushDeviceRequest,
} from '@/services/api/contracts';
import {
  APPOINTMENT_NOTIFICATION_CHANNEL_ID,
  createAppointmentNotificationChannel,
} from '@/services/notifications/notification-channel';
import { formatDateTime } from '@/utils/formatters';

export type DeviceNotificationPermission = 'denied' | 'granted' | 'unsupported';

let configured = false;
const installationIdKey = 'ayarla.push-installation-id';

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

export async function getDevicePushRegistration(): Promise<RegisterPushDeviceRequest | null> {
  if (!Device.isDevice || (Platform.OS !== 'android' && Platform.OS !== 'ios')) {
    return null;
  }
  if ((await getDeviceNotificationPermission()) !== 'granted') {
    return null;
  }

  const projectId =
    Constants.expoConfig?.extra?.eas?.projectId ?? Constants.easConfig?.projectId;
  if (typeof projectId !== 'string' || !projectId) {
    return null;
  }

  let deviceInstallationId = await SecureStore.getItemAsync(installationIdKey);
  if (!deviceInstallationId) {
    deviceInstallationId = Crypto.randomUUID();
    await SecureStore.setItemAsync(installationIdKey, deviceInstallationId);
  }
  const expoPushToken = (
    await Notifications.getExpoPushTokenAsync({ projectId })
  ).data;
  return {
    deviceInstallationId,
    expoPushToken,
    platform:
      Platform.OS === 'android' ? PushDevicePlatform.Android : PushDevicePlatform.Ios,
  };
}

export async function getDeviceInstallationId() {
  return SecureStore.getItemAsync(installationIdKey);
}

export function addNotificationResponseListener(onUrl: (url: string) => void) {
  const subscription = Notifications.addNotificationResponseReceivedListener((response) => {
    const url = response.notification.request.content.data?.url;
    if (typeof url === 'string') onUrl(url);
  });
  return () => subscription.remove();
}

export function getInitialNotificationUrl() {
  const url = Notifications.getLastNotificationResponse()?.notification.request.content.data
    ?.url;
  return typeof url === 'string' ? url : null;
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
