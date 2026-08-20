import { StyleSheet } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { spacing } from '@/constants/theme';

export function MetricCard({ label, value }: { label: string; value: string }) {
  return (
    <AppCard style={styles.card}>
      <AppText muted variant="caption">
        {label}
      </AppText>
      <AppText variant="title">{value}</AppText>
    </AppCard>
  );
}

const styles = StyleSheet.create({
  card: { flex: 1, gap: spacing.xs, minWidth: 190 },
});
