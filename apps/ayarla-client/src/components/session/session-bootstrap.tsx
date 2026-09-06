import { type ReactNode, useEffect } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { BrandMark } from '@/components/ui/brand-mark';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useSessionStore } from '@/services/session/session-store';

type SessionBootstrapProps = {
  children: ReactNode;
};

export function SessionBootstrap({ children }: SessionBootstrapProps) {
  const hydrate = useSessionStore((state) => state.hydrate);
  const error = useSessionStore((state) => state.error);
  const status = useSessionStore((state) => state.status);
  const theme = useAppTheme();

  useEffect(() => {
    void hydrate();
  }, [hydrate]);

  if (status === 'hydrating') {
    return (
      <View style={[styles.loading, { backgroundColor: theme.background }]}>
        <BrandMark />
        <ActivityIndicator color={theme.primary} size="small" />
      </View>
    );
  }

  if (status === 'hydration-error') {
    return (
      <View style={[styles.loading, { backgroundColor: theme.background }]}>
        <BrandMark />
        <AppText accessibilityRole="alert" muted style={styles.errorMessage}>
          {error ?? 'Oturum bilgileri şu anda yenilenemedi.'}
        </AppText>
        <AppButton label="Tekrar dene" onPress={() => void hydrate()} />
      </View>
    );
  }

  return children;
}

const styles = StyleSheet.create({
  loading: {
    alignItems: 'center',
    flex: 1,
    gap: spacing.lg,
    justifyContent: 'center',
    padding: spacing.xl,
  },
  errorMessage: {
    maxWidth: 420,
    textAlign: 'center',
  },
});
