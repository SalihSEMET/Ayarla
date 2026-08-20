import { ActivityIndicator, StyleSheet, View } from 'react-native';

import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppButton } from './app-button';
import { AppText } from './app-text';

export function LoadingState({ label = 'Yükleniyor…' }: { label?: string }) {
  const theme = useAppTheme();
  return (
    <View accessibilityLiveRegion="polite" style={styles.state}>
      <ActivityIndicator color={theme.primary} />
      <AppText muted>{label}</AppText>
    </View>
  );
}

type EmptyStateProps = {
  actionLabel?: string;
  description: string;
  onAction?: () => void;
  title: string;
};

export function EmptyState({
  actionLabel,
  description,
  onAction,
  title,
}: EmptyStateProps) {
  const theme = useAppTheme();
  return (
    <View style={[styles.state, styles.box, { borderColor: theme.border }]}>
      <AppText variant="heading">{title}</AppText>
      <AppText muted style={styles.centered}>
        {description}
      </AppText>
      {actionLabel && onAction ? (
        <AppButton label={actionLabel} onPress={onAction} variant="secondary" />
      ) : null}
    </View>
  );
}

type ErrorStateProps = {
  message?: string;
  onRetry?: () => void;
};

export function ErrorState({ message, onRetry }: ErrorStateProps) {
  const theme = useAppTheme();
  return (
    <View
      accessibilityLiveRegion="assertive"
      style={[styles.state, styles.box, { backgroundColor: theme.dangerSoft }]}>
      <AppText style={{ color: theme.danger }} variant="bodyStrong">
        Bir şeyler ters gitti
      </AppText>
      <AppText style={[styles.centered, { color: theme.danger }]}>
        {message ?? 'İşlem şu anda tamamlanamadı.'}
      </AppText>
      {onRetry ? <AppButton label="Tekrar dene" onPress={onRetry} variant="ghost" /> : null}
    </View>
  );
}

const styles = StyleSheet.create({
  box: {
    borderRadius: radii.lg,
    borderWidth: 1,
    padding: spacing.xl,
  },
  centered: {
    maxWidth: 480,
    textAlign: 'center',
  },
  state: {
    alignItems: 'center',
    gap: spacing.sm,
    justifyContent: 'center',
    minHeight: 180,
  },
});
