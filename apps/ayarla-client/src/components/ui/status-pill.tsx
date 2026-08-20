import { StyleSheet, View } from 'react-native';

import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

type StatusPillProps = {
  label: string;
  tone?: 'danger' | 'info' | 'neutral' | 'success' | 'warning';
};

export function StatusPill({ label, tone = 'success' }: StatusPillProps) {
  const theme = useAppTheme();
  const colors = {
    danger: { background: theme.dangerSoft, foreground: theme.danger },
    info: { background: theme.infoSoft, foreground: theme.info },
    neutral: { background: theme.surfaceMuted, foreground: theme.textMuted },
    success: { background: theme.primarySoft, foreground: theme.primary },
    warning: { background: theme.warningSoft, foreground: theme.warning },
  }[tone];

  return (
    <View style={[styles.pill, { backgroundColor: colors.background }]}>
      <View style={[styles.dot, { backgroundColor: colors.foreground }]} />
      <AppText style={{ color: colors.foreground }} variant="caption">
        {label}
      </AppText>
    </View>
  );
}

const styles = StyleSheet.create({
  dot: {
    borderRadius: radii.pill,
    height: 7,
    width: 7,
  },
  pill: {
    alignItems: 'center',
    alignSelf: 'flex-start',
    borderRadius: radii.pill,
    flexDirection: 'row',
    gap: spacing.xs,
    paddingHorizontal: spacing.sm,
    paddingVertical: spacing.xs,
  },
});
