import { type ReactNode } from 'react';
import { StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';

import { radii, shadows, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

type AppCardProps = {
  children: ReactNode;
  padded?: boolean;
  style?: StyleProp<ViewStyle>;
};

export function AppCard({ children, padded = true, style }: AppCardProps) {
  const theme = useAppTheme();

  return (
    <View
      style={[
        styles.card,
        shadows.card,
        {
          backgroundColor: theme.surface,
          borderColor: theme.border,
        },
        padded && styles.padded,
        style,
      ]}>
      {children}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    borderRadius: radii.lg,
    borderWidth: 1,
    overflow: 'hidden',
  },
  padded: {
    padding: spacing.lg,
  },
});
