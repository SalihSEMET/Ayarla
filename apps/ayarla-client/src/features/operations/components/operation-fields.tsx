import { randomUUID } from 'expo-crypto';
import { useRef } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppSelectField } from '@/components/ui/app-select-field';
import { AppText } from '@/components/ui/app-text';
import { ErrorState } from '@/components/ui/async-state';
import { spacing } from '@/constants/theme';

export const opsStyles = StyleSheet.create({ stack: { gap: spacing.md }, row: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm }, grow: { flex: 1, minWidth: 160 } });
export function OperationFeedback({ error, success }: { error: Error | null; success?: boolean }) {
  return error ? <ErrorState message={error.message} /> : success ? <AppText accessibilityLiveRegion="polite">Kaydedildi.</AppText> : null;
}
export function IdSelect({ label, items, value, onChange, allLabel }: { label: string; items: { id: string; name: string }[]; value: string; onChange: (value: string) => void; allLabel?: string }) {
  return <AppSelectField label={label} placeholder="Seç" options={[
    ...(allLabel ? [{ label: allLabel, value: -1 }] : []), ...items.map((item, i) => ({ label: item.name, value: i })),
  ]} value={value ? items.findIndex(x => x.id === value) : allLabel ? -1 : null} onChange={i => onChange(items[i]?.id ?? '')} />;
}
export function Toggle({ label, value, onChange }: { label: string; value: boolean; onChange: (value: boolean) => void }) {
  return <Pressable accessibilityRole="checkbox" accessibilityLabel={label} accessibilityState={{ checked: value }} onPress={() => onChange(!value)} style={{ paddingVertical: 12 }}>
    <AppText>{value ? '☑' : '☐'} {label}</AppText>
  </Pressable>;
}
export function DateRange({ from, to, onFrom, onTo }: { from: string; to: string; onFrom: (value: string) => void; onTo: (value: string) => void }) {
  return <View style={opsStyles.row}>
    <View style={opsStyles.grow}><AppDateTimeField mode="date" label="Başlangıç tarihi" value={from} onChangeText={onFrom} /></View>
    <View style={opsStyles.grow}><AppDateTimeField mode="date" label="Bitiş tarihi" value={to} onChangeText={onTo} /></View>
  </View>;
}
// A retry with the same intent must keep its request ID, including after a lost response.
export function useIntentId() {
  const last = useRef<{ payload: string; id: string } | null>(null);
  return (value: unknown) => {
    const payload = JSON.stringify(value);
    if (last.current?.payload !== payload) last.current = { payload, id: randomUUID() };
    return last.current.id;
  };
}
