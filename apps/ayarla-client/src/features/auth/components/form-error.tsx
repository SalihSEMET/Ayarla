import { StyleSheet, View } from 'react-native';

import { AppText } from '@/components/ui/app-text';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

type FormErrorProps = {
  message?: string | null;
};

export function FormError({ message }: FormErrorProps) {
  const theme = useAppTheme();
  if (!message) {
    return null;
  }

  return (
    <View
      accessibilityLiveRegion="assertive"
      accessibilityRole="alert"
      style={[styles.container, { backgroundColor: theme.dangerSoft }]}>
      <AppText style={{ color: theme.danger }} variant="caption">
        {message}
      </AppText>
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    borderRadius: radii.sm,
    paddingHorizontal: spacing.sm,
    paddingVertical: spacing.sm,
  },
});
