import type { BottomTabNavigationOptions } from 'expo-router/js-tabs';
import { Platform, useWindowDimensions } from 'react-native';

import { PortalTabIcon, type PortalTabIconName } from '@/components/ui/portal-tab-icon';

import { useAppTheme } from './use-app-theme';

const icons: Record<string, PortalTabIconName> = { account: 'account', appointments: 'calendar', attendance: 'qr', favorites: 'favorites',
  messages: 'messages', more: 'settings', services: 'services', team: 'team' };

export function usePortalTabOptions(home: PortalTabIconName) {
  const theme = useAppTheme();
  const { width } = useWindowDimensions();
  const sidebar = Platform.OS === 'web' && width >= 1024;
  return ({ route }: { route: { name: string } }): BottomTabNavigationOptions => ({
    headerShown: false,
    sceneStyle: { backgroundColor: theme.background },
    tabBarActiveTintColor: theme.primary,
    tabBarInactiveTintColor: theme.textMuted,
    tabBarActiveBackgroundColor: theme.primarySoft,
    tabBarPosition: sidebar ? 'left' : 'bottom',
    tabBarLabelPosition: sidebar ? 'beside-icon' : 'below-icon',
    tabBarHideOnKeyboard: true,
    tabBarStyle: { backgroundColor: theme.surface, borderTopColor: theme.border,
      borderRightColor: theme.border, ...(sidebar ? { width: 220, paddingTop: 24 } : {}) },
    tabBarItemStyle: { minHeight: 56, ...(sidebar ? { marginHorizontal: 8, marginBottom: 8, borderRadius: 12 } : {}) },
    tabBarIcon: ({ color, size }) => <PortalTabIcon name={route.name === 'index' ? home : icons[route.name] ?? 'dashboard'} color={String(color)} size={size} />,
  });
}
