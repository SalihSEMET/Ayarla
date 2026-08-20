import { Tabs } from 'expo-router';

import { useAppTheme } from '@/hooks/use-app-theme';

export default function OwnerTabsLayout() {
  const theme = useAppTheme();

  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        sceneStyle: { backgroundColor: theme.background },
        tabBarActiveTintColor: theme.primary,
        tabBarInactiveTintColor: theme.textMuted,
        tabBarStyle: { backgroundColor: theme.surface, borderTopColor: theme.border },
      }}>
      <Tabs.Screen name="index" options={{ title: 'Özet' }} />
      <Tabs.Screen name="team" options={{ title: 'Ekip' }} />
      <Tabs.Screen name="attendance" options={{ title: 'Mesai QR' }} />
      <Tabs.Screen name="messages" options={{ title: 'Mesajlar' }} />
      <Tabs.Screen name="more" options={{ title: 'Ayarlar' }} />
    </Tabs>
  );
}
