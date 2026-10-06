import { Tabs } from 'expo-router';

import { usePortalTabOptions } from '@/hooks/use-portal-tab-options';

export default function OwnerTabsLayout() {
  const screenOptions = usePortalTabOptions('dashboard');

  return (
    <Tabs screenOptions={screenOptions}>
      <Tabs.Screen name="index" options={{ title: 'Özet' }} />
      <Tabs.Screen name="team" options={{ title: 'Ekip' }} />
      <Tabs.Screen name="attendance" options={{ title: 'Mesai QR' }} />
      <Tabs.Screen name="messages" options={{ title: 'Mesajlar' }} />
      <Tabs.Screen name="more" options={{ title: 'Ayarlar' }} />
    </Tabs>
  );
}
