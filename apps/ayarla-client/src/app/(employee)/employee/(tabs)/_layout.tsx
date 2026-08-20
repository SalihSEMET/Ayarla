import { Tabs } from 'expo-router';

import { useAppTheme } from '@/hooks/use-app-theme';

export default function EmployeeTabsLayout() {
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
      <Tabs.Screen name="index" options={{ title: 'Program' }} />
      <Tabs.Screen name="attendance" options={{ title: 'Mesai QR' }} />
      <Tabs.Screen name="services" options={{ title: 'Hizmetler' }} />
      <Tabs.Screen name="messages" options={{ title: 'Mesajlar' }} />
      <Tabs.Screen name="account" options={{ title: 'Hesabım' }} />
    </Tabs>
  );
}
