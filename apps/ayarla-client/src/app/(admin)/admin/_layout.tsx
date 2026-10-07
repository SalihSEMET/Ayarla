import { Tabs } from 'expo-router';

import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';
import { useAppTheme } from '@/hooks/use-app-theme';

export default function AdminTabsLayout() {
  const theme = useAppTheme();
  return (
    <Tabs
      screenLayout={navigationScreenLayout}
      screenOptions={{
        headerShown: false,
        sceneStyle: { backgroundColor: theme.background },
        tabBarActiveTintColor: theme.primary,
        tabBarInactiveTintColor: theme.textMuted,
        tabBarStyle: { backgroundColor: theme.surface, borderTopColor: theme.border },
      }}>
      <Tabs.Screen name="index" options={{ title: 'Özet' }} />
      <Tabs.Screen name="businesses" options={{ title: 'İşletmeler' }} />
      <Tabs.Screen name="account" options={{ title: 'Hesabım' }} />
    </Tabs>
  );
}
