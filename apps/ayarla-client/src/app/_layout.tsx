import '@/global.css';

import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';

import { NotificationInboxBadge } from '@/components/session/notification-inbox-badge';
import { NotificationInboxBridge } from '@/components/session/notification-inbox-bridge';
import { PushRegistrationBridge } from '@/components/session/push-registration-bridge';
import { RealtimeNotificationBridge } from '@/components/session/realtime-notification-bridge';
import { SessionBootstrap } from '@/components/session/session-bootstrap';
import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';
import { AppProviders } from '@/providers/app-providers';

export const unstable_settings = {
  initialRouteName: 'index',
};

export default function RootLayout() {
  return (
    <AppProviders>
      <SessionBootstrap>
        <RealtimeNotificationBridge />
        <PushRegistrationBridge />
        <NotificationInboxBridge />
        <StatusBar style="auto" />
        <NotificationInboxBadge />
        <Stack screenLayout={navigationScreenLayout} screenOptions={{ headerShown: false }} />
      </SessionBootstrap>
    </AppProviders>
  );
}
