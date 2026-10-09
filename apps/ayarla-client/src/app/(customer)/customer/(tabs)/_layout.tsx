import { Tabs } from 'expo-router';

import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';
import { usePortalTabOptions } from '@/hooks/use-portal-tab-options';

export default function CustomerTabsLayout() {
  const screenOptions = usePortalTabOptions('discover');

  return (
    <Tabs screenLayout={navigationScreenLayout} screenOptions={screenOptions}>
      <Tabs.Screen name="index" options={{ title: 'Keşfet' }} />
      <Tabs.Screen name="favorites" options={{ title: 'Favorilerim' }} />
      <Tabs.Screen name="appointments" options={{ title: 'Randevular' }} />
      <Tabs.Screen name="messages" options={{ title: 'Mesajlar' }} />
      <Tabs.Screen name="account" options={{ title: 'Hesabım' }} />
    </Tabs>
  );
}
