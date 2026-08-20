import { type ComponentProps } from 'react';
import { Text } from 'react-native';

import { typography } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

type TextVariant = keyof typeof typography;

type AppTextProps = ComponentProps<typeof Text> & {
  muted?: boolean;
  variant?: TextVariant;
};

export function AppText({
  muted = false,
  style,
  variant = 'body',
  ...props
}: AppTextProps) {
  const theme = useAppTheme();

  return (
    <Text
      {...props}
      style={[
        typography[variant],
        { color: muted ? theme.textMuted : theme.text },
        style,
      ]}
    />
  );
}
