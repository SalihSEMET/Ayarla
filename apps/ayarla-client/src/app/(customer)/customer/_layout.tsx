import { Stack } from 'expo-router';

import { navigationScreenLayout } from '@/components/ui/navigation-screen-layout';

export default function CustomerStackLayout() {
  return <Stack screenLayout={navigationScreenLayout} screenOptions={{ headerShown: false }} />;
}
