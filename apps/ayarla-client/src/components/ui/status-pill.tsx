import { StyleSheet, View } from 'react-native';

import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

type StatusPillProps = {
  label: string;
};

export function StatusPill({ label }: StatusPillProps) {
  const theme = useAppTheme();

  return (
    <View style={[styles.pill, { backgroundColor: theme.primarySoft }]}>
      <View style={[styles.dot, { backgroundColor: theme.primary }]} />
      <AppText style={{ color: theme.primary }} variant="caption">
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
