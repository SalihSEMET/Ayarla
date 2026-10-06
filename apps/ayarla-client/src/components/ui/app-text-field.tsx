import { useState } from 'react';
import {
  StyleSheet,
  TextInput,
  type TextInputProps,
  View,
} from 'react-native';

import { radii, spacing, typography } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

type AppTextFieldProps = TextInputProps & {
  error?: string;
  helperText?: string;
  label: string;
};

export function AppTextField({
  error,
  helperText,
  label,
  onBlur,
  onFocus,
  style,
  ...props
}: AppTextFieldProps) {
  const theme = useAppTheme();
  const [focused, setFocused] = useState(false);
  const supportingText = error ?? helperText;

  return (
    <View style={styles.wrapper}>
      <AppText variant="caption">{label}</AppText>
      <TextInput
        {...props}
        accessibilityLabel={props.accessibilityLabel ?? label}
        accessibilityHint={error ?? props.accessibilityHint ?? helperText}
        aria-invalid={Boolean(error)}
        onBlur={(event) => {
          setFocused(false);
          onBlur?.(event);
        }}
        onFocus={(event) => {
          setFocused(true);
          onFocus?.(event);
        }}
        placeholderTextColor={theme.textMuted}
        selectionColor={theme.primary}
        style={[
          styles.input,
          typography.body,
          {
            backgroundColor: theme.surface,
            borderColor: error ? theme.danger : focused ? theme.primary : theme.textMuted,
            color: theme.text,
          },
          style,
        ]}
      />
      {supportingText ? (
        <AppText
          accessibilityRole={error ? 'alert' : undefined}
          accessibilityLiveRegion="polite"
          style={{ color: error ? theme.danger : theme.textMuted }}
          variant="caption">
          {supportingText}
        </AppText>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  input: {
    minHeight: 52,
    borderRadius: radii.md,
    borderWidth: 1,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  wrapper: {
    gap: spacing.xs,
    width: '100%',
  },
});
