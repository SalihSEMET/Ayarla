import { DateTimePicker } from '@expo/ui/community/datetime-picker';
import { useState } from 'react';
import { Platform, View } from 'react-native';

import { spacing } from '@/constants/theme';
import { formatDateLabel, getLocalDateKey } from '@/utils/formatters';
import { isValidDateKey, isValidTimeKey } from '@/utils/input-values';

import { AppButton } from './app-button';
import { AppText } from './app-text';

export type AppDateTimeFieldProps = {
  label: string;
  mode?: 'date' | 'time';
  value: string;
  onChangeText: (value: string) => void;
  helperText?: string;
};

export function AppDateTimeField({ label, mode = 'date', value, onChangeText, helperText }: AppDateTimeFieldProps) {
  const [open, setOpen] = useState(false);
  const valid = mode === 'date' ? isValidDateKey(value) : isValidTimeKey(value);
  // These are business wall-clock fields, not instants. Do not convert them to UTC.
  const date = mode === 'date' && valid ? new Date(`${value}T12:00:00`)
    : mode === 'time' && valid ? new Date(`2000-01-01T${value}:00`) : new Date();
  return <View style={{ gap: spacing.xs }}>
    <AppText variant="caption">{label}</AppText>
    <AppButton label={valid ? (mode === 'date' ? formatDateLabel(value) : value) : `${label} seç`}
      accessibilityLabel={`${label}: ${valid ? value : 'seçilmedi'}. Seçiciyi aç`}
      onPress={() => setOpen(true)} variant="secondary" />
    {helperText ? <AppText muted variant="caption">{helperText}</AppText> : null}
    {open ? <>
      <DateTimePicker value={date} mode={mode} is24Hour locale="tr_TR"
        onDismiss={() => setOpen(false)}
        onValueChange={(_event, selected) => {
          onChangeText(mode === 'date' ? getLocalDateKey(selected)
            : `${String(selected.getHours()).padStart(2, '0')}:${String(selected.getMinutes()).padStart(2, '0')}`);
          if (Platform.OS === 'android') setOpen(false);
        }} />
      {Platform.OS === 'ios' ? <AppButton label="Seçimi tamamla" onPress={() => setOpen(false)} variant="ghost" /> : null}
    </> : null}
  </View>;
}
