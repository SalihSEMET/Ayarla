import '@/global.css';

import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';

import { DemoBanner, DemoBootstrap } from '@/components/demo/demo-bootstrap';
import { NotificationInboxBadge } from '@/components/session/notification-inbox-badge';
import { NotificationInboxBridge } from '@/components/session/notification-inbox-bridge';
import { PushRegistrationBridge } from '@/components/session/push-registration-bridge';
import { RealtimeNotificationBridge } from '@/components/session/realtime-notification-bridge';
import { SessionBootstrap } from '@/components/session/session-bootstrap';
import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';
import { AppProviders } from '@/providers/app-providers';
import { isolatedDemoEnabled } from '@/services/demo/demo-visit';

export const unstable_settings = {
  initialRouteName: 'index',
};

export default function RootLayout() {
  return (
    <AppProviders>
      <DemoBootstrap>
        <SessionBootstrap>
          <DemoBanner />
          <RealtimeNotificationBridge />
          {isolatedDemoEnabled ? null : <PushRegistrationBridge />}
          <NotificationInboxBridge />
          <StatusBar style="auto" />
          <NotificationInboxBadge />
          <Stack screenLayout={navigationScreenLayout} screenOptions={{ headerShown: false }} />
        </SessionBootstrap>
      </DemoBootstrap>
    </AppProviders>
  );
}
