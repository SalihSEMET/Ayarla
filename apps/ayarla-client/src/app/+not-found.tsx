import { Link, Stack } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

export default function NotFoundScreen() {
  const theme = useAppTheme();

  return (
    <AppScreen scroll={false}>
      <Stack.Screen options={{ title: 'Sayfa bulunamadı' }} />
      <AppTopBar backHref="/discover" />
      <View style={styles.content}>
        <AppText variant="title">Bu sayfa bulunamadı.</AppText>
        <AppText muted>Bağlantı değişmiş veya kaldırılmış olabilir.</AppText>
        <Link href="/" style={{ color: theme.primary }}>
          Ana sayfaya dön
        </Link>
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  content: {
    alignItems: 'center',
    flex: 1,
    gap: spacing.md,
    justifyContent: 'center',
  },
});
