import { Stack } from 'expo-router';

import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';

export default function OwnerStackLayout() {
  return <Stack screenLayout={navigationScreenLayout} screenOptions={{ headerShown: false }} />;
}
