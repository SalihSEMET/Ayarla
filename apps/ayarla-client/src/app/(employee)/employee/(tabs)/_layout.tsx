import { Tabs } from 'expo-router';

import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';
import { usePortalTabOptions } from '@/hooks/use-portal-tab-options';

export default function EmployeeTabsLayout() {
  const screenOptions = usePortalTabOptions('calendar');

  return (
    <Tabs screenLayout={navigationScreenLayout} screenOptions={screenOptions}>
      <Tabs.Screen name="index" options={{ title: 'Program' }} />
      <Tabs.Screen name="attendance" options={{ title: 'Mesai QR' }} />
      <Tabs.Screen name="services" options={{ title: 'Hizmetler' }} />
      <Tabs.Screen name="messages" options={{ title: 'Mesajlar' }} />
      <Tabs.Screen name="account" options={{ title: 'Hesabım' }} />
    </Tabs>
  );
}
