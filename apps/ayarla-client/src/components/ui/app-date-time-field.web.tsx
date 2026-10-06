import { useId } from 'react';
import { View } from 'react-native';

import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import type { AppDateTimeFieldProps } from './app-date-time-field';
import { AppText } from './app-text';

export function AppDateTimeField({ label, mode = 'date', value, onChangeText, helperText }: AppDateTimeFieldProps) {
  const id = useId();
  const theme = useAppTheme();
  return <View style={{ gap: spacing.xs }}>
    <label htmlFor={id} style={{ color: theme.text, fontSize: 13, fontWeight: 600 }}>{label}</label>
    <input id={id} type={mode} value={value} lang="tr" aria-describedby={helperText ? `${id}-help` : undefined}
      step={mode === 'time' ? 60 : undefined} onChange={event => onChangeText(event.currentTarget.value)}
      style={{ background: theme.surface, color: theme.text, border: `1px solid ${theme.textMuted}`,
        borderRadius: 16, minHeight: 48, padding: '8px 12px', font: 'inherit', width: '100%', boxSizing: 'border-box',
        colorScheme: theme.background === '#08130F' ? 'dark' : 'light' }} />
    {helperText ? <View nativeID={`${id}-help`}><AppText muted variant="caption">{helperText}</AppText></View> : null}
  </View>;
}
