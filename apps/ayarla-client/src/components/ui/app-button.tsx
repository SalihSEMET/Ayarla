import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';

import { layout, radii, spacing, typography } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

type ButtonVariant = 'primary' | 'secondary' | 'danger' | 'ghost';

type AppButtonProps = {
  accessibilityLabel?: string;
  selected?: boolean;
  disabled?: boolean;
  fullWidth?: boolean;
  label: string;
  loading?: boolean;
  onPress: () => void;
  testID?: string;
  variant?: ButtonVariant;
};

export function AppButton({
  accessibilityLabel,
  selected,
  disabled = false,
  fullWidth = false,
  label,
  loading = false,
  onPress,
  testID,
  variant = 'primary',
}: AppButtonProps) {
  const theme = useAppTheme();
  const isDisabled = disabled || loading;
  const backgroundColor = {
    danger: theme.danger,
    ghost: 'transparent',
    primary: theme.primary,
    secondary: theme.primarySoft,
  }[variant];
  const textColor = {
    danger: theme.onPrimary,
    ghost: theme.primary,
    primary: theme.onPrimary,
    secondary: theme.primary,
  }[variant];

  return (
    <Pressable
      accessibilityLabel={accessibilityLabel ?? label}
      accessibilityRole="button"
      accessibilityState={{ disabled: isDisabled, busy: loading, selected }}
      disabled={isDisabled}
      onPress={onPress}
      testID={testID}
      style={({ pressed }) => [
        styles.button,
        fullWidth && styles.fullWidth,
        { backgroundColor, borderColor: variant === 'ghost' ? theme.textMuted : backgroundColor },
        pressed && !isDisabled && { opacity: 0.82 },
        isDisabled && styles.disabled,
      ]}>
      <View style={styles.content}>
        {loading ? <ActivityIndicator color={textColor} size="small" /> : null}
        <AppText style={[typography.bodyStrong, { color: textColor }]}>{label}</AppText>
      </View>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  button: {
    minHeight: layout.tapTarget,
    alignItems: 'center',
    justifyContent: 'center',
    borderRadius: radii.md,
    borderWidth: 1,
    paddingHorizontal: spacing.lg,
    paddingVertical: spacing.sm,
  },
  content: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.xs,
  },
  disabled: {
    opacity: 0.5,
  },
  fullWidth: {
    width: '100%',
  },
});
