import { Link, useRouter } from 'expo-router';
import { Platform, Pressable, StyleSheet, View } from 'react-native';

import { palette, radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

type BrandMarkProps = {
  compact?: boolean;
};

export function BrandMark({ compact = false }: BrandMarkProps) {
  const theme = useAppTheme();
  const router = useRouter();
  const mark = (
    <Pressable
      accessibilityRole="link"
      accessibilityLabel="Ayarla · Keşfet"
      onPress={Platform.OS === 'web' ? undefined : () => router.navigate('/discover')}
      style={styles.wrapper}>
      <View style={styles.symbol}>
        <View style={styles.symbolDot} />
        <View style={styles.symbolBar} />
      </View>
      {!compact ? (
        <AppText style={[styles.wordmark, { color: theme.primary }]} variant="heading">
          Ayarla
        </AppText>
      ) : null}
    </Pressable>
  );
  // A real href makes keyboard navigation and browser link behavior work on web.
  return Platform.OS === 'web' ? <Link href="/discover" asChild>{mark}</Link> : mark;
}

const styles = StyleSheet.create({
  symbol: {
    alignItems: 'center',
    backgroundColor: palette.forest700,
    borderRadius: radii.sm,
    height: 36,
    justifyContent: 'center',
    position: 'relative',
    width: 36,
  },
  symbolBar: {
    backgroundColor: palette.white,
    borderRadius: radii.pill,
    height: 4,
    transform: [{ rotate: '-38deg' }],
    width: 19,
  },
  symbolDot: {
    backgroundColor: palette.amber500,
    borderRadius: radii.pill,
    height: 6,
    position: 'absolute',
    right: 7,
    top: 7,
    width: 6,
  },
  wordmark: {
    letterSpacing: -0.8,
  },
  wrapper: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.sm,
  },
});
