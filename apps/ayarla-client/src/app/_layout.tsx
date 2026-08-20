import '@/global.css';

import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';

import { SessionBootstrap } from '@/components/session/session-bootstrap';
import { AppProviders } from '@/providers/app-providers';

export const unstable_settings = {
  initialRouteName: 'index',
};

export default function RootLayout() {
  return (
    <AppProviders>
      <SessionBootstrap>
        <StatusBar style="auto" />
        <Stack screenOptions={{ headerShown: false }} />
      </SessionBootstrap>
    </AppProviders>
  );
}
