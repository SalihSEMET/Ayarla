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
import type { InboxNotification } from '@/services/api/notification-inbox-api';
import {
  APPOINTMENT_NOTIFICATION_CHANNEL_ID,
  createAppointmentNotificationChannel,
} from '@/services/notifications/notification-channel';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';

import { claimNativeNotification, releaseNativeNotification } from './notification-claims.native';
import { getSafeNotificationUrl } from './notification-presentation';

export type DeviceNotificationPermission = 'denied' | 'granted' | 'unsupported';

let configured = false;
const installationIdKey = 'ayarla.push-installation-id';

async function configureNotifications() {
  if (configured) return;
  Notifications.setNotificationHandler({
    handleNotification: async (notification) => {
      const data = notification.request.content.data ?? {};
      const userId = useSessionStore.getState().session?.userId;
      const show = Boolean(userId && data.recipientUserId === userId &&
        (data.source === 'local' || (typeof data.idempotencyKey === 'string' &&
          await claimNativeNotification(userId, data.idempotencyKey))));
      const current = show && useSessionStore.getState().session?.userId === userId;
      return { shouldPlaySound: current, shouldSetBadge: false, shouldShowBanner: current, shouldShowList: current };
    },
  });
  if (Platform.OS === 'android') {
    await Notifications.setNotificationChannelAsync(
      APPOINTMENT_NOTIFICATION_CHANNEL_ID,
      createAppointmentNotificationChannel(Notifications.AndroidImportance.HIGH),
    );
  }
  configured = true;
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
    throw new Error('EAS proje kimliği yapılandırılmamış.');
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
    const data = response.notification.request.content.data ?? {};
    const userId = useSessionStore.getState().session?.userId;
    if (!userId || data.recipientUserId !== userId) return;
    if (typeof data.idempotencyKey === 'string') void claimNativeNotification(userId, data.idempotencyKey).catch(() => undefined);
    const url = getSafeNotificationUrl(data.url);
    if (url) onUrl(url);
    Notifications.clearLastNotificationResponse();
  });
  return () => subscription.remove();
}

export function getInitialNotificationUrl() {
  const data = Notifications.getLastNotificationResponse()?.notification.request.content.data;
  const userId = useSessionStore.getState().session?.userId;
  if (!userId || data?.recipientUserId !== userId) return null;
  if (typeof data.idempotencyKey === 'string') void claimNativeNotification(userId, data.idempotencyKey).catch(() => undefined);
  const url = getSafeNotificationUrl(data.url);
  Notifications.clearLastNotificationResponse();
  return url;
}

export function addPushTokenChangeListener(onChange: () => void) {
  const subscription = Notifications.addPushTokenListener(() => onChange());
  return () => subscription.remove();
}

export async function presentAppointmentReminder(
  reminder: AppointmentReminderNotification,
) {
  if (reminder.allowDevicePresentation === false) return;
  if ((await getDeviceNotificationPermission()) !== 'granted') return;
  const userId = useSessionStore.getState().session?.userId;
  if (!userId || userId !== reminder.recipientUserId ||
      !await claimNativeNotification(userId, reminder.idempotencyKey)) return;
  if (useSessionStore.getState().session?.userId !== userId) return;
  const timing =
    reminder.type === AppointmentReminderType.OneDayBefore ? 'yarın' : '2 saat içinde';
  try { await Notifications.scheduleNotificationAsync({
    content: {
      body: `${reminder.businessName} randevun ${timing}. ${formatDateTime(reminder.appointmentStartAtUtc)}`,
      data: {
        appointmentId: reminder.appointmentId,
        businessId: reminder.businessId,
        reminderId: reminder.reminderId,
        idempotencyKey: reminder.idempotencyKey,
        recipientUserId: userId,
        source: 'local',
        url: '/customer/appointments',
      },
      sound: 'default',
      title: 'Randevu hatırlatması',
    },
    trigger:
      Platform.OS === 'android'
        ? { channelId: APPOINTMENT_NOTIFICATION_CHANNEL_ID }
        : null,
  }); } catch (error) {
    await releaseNativeNotification(userId, reminder.idempotencyKey);
    throw error;
  }
}

export async function presentInboxNotification(notification: InboxNotification) {
  if (notification.allowDevicePresentation === false) return;
  if ((await getDeviceNotificationPermission()) !== 'granted') return;
  const userId = useSessionStore.getState().session?.userId;
  if (!userId || userId !== notification.recipientUserId || notification.readAtUtc ||
      !await claimNativeNotification(userId, notification.idempotencyKey)) return;
  if (useSessionStore.getState().session?.userId !== userId) return;
  try {
    await Notifications.scheduleNotificationAsync({ content: { title: notification.title, body: notification.body,
      sound: 'default', data: { idempotencyKey: notification.idempotencyKey, recipientUserId: userId, source: 'local',
        notificationId: notification.id, url: getSafeNotificationUrl(notification.targetUrl) ?? '/notifications' } },
      trigger: Platform.OS === 'android' ? { channelId: APPOINTMENT_NOTIFICATION_CHANNEL_ID } : null });
  } catch (error) {
    await releaseNativeNotification(userId, notification.idempotencyKey);
    throw error;
  }
}
