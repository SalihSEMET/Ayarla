import { useMemo, useState } from 'react';
import {
  ActivityIndicator,
  FlatList,
  Modal,
  Pressable,
  StyleSheet,
  TextInput,
  View,
} from 'react-native';

import { layout, radii, spacing, typography } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

import { AppText } from './app-text';

export type SelectOption = {
  label: string;
  value: number;
};

type AppSelectFieldProps = {
  disabled?: boolean;
  emptyMessage?: string;
  error?: string;
  helperText?: string;
  label: string;
  loading?: boolean;
  onChange: (value: number) => void;
  options: SelectOption[];
  placeholder: string;
  searchPlaceholder?: string;
  value: number | null;
};

export function normalizeSelectSearch(value: string) {
  return value.trim().toLocaleLowerCase('tr-TR');
}

export function AppSelectField({
  disabled = false,
  emptyMessage = 'Sonuç bulunamadı.',
  error,
  helperText,
  label,
  loading = false,
  onChange,
  options,
  placeholder,
  searchPlaceholder = 'Ara...',
  value,
}: AppSelectFieldProps) {
  const theme = useAppTheme();
  const [open, setOpen] = useState(false);
  const [search, setSearch] = useState('');
  const selected = options.find((option) => option.value === value);
  const supportingText = error ?? helperText;
  const filteredOptions = useMemo(() => {
    const normalizedSearch = normalizeSelectSearch(search);
    if (!normalizedSearch) {
      return options;
    }

    return options.filter((option) =>
      normalizeSelectSearch(option.label).includes(normalizedSearch),
    );
  }, [options, search]);
  const isDisabled = disabled || loading;

  const close = () => {
    setOpen(false);
    setSearch('');
  };

  return (
    <View style={styles.wrapper}>
      <AppText variant="caption">{label}</AppText>
      <Pressable
        accessibilityLabel={`${label}: ${selected?.label ?? placeholder}`}
        accessibilityRole="button"
        accessibilityState={{ disabled: isDisabled, expanded: open }}
        disabled={isDisabled}
        onPress={() => setOpen(true)}
        style={({ pressed }) => [
          styles.field,
          {
            backgroundColor: theme.surface,
            borderColor: error ? theme.danger : open ? theme.primary : theme.textMuted,
          },
          pressed && !isDisabled && styles.pressed,
          isDisabled && styles.disabled,
        ]}>
        <AppText
          numberOfLines={1}
          style={{ color: selected ? theme.text : theme.textMuted }}>
          {loading ? 'Yükleniyor...' : selected?.label ?? placeholder}
        </AppText>
        {loading ? (
          <ActivityIndicator color={theme.primary} size="small" />
        ) : (
          <AppText aria-hidden style={{ color: theme.textMuted }}>
            ⌄
          </AppText>
        )}
      </Pressable>
      {supportingText ? (
        <AppText
          accessibilityLiveRegion="polite"
          style={{ color: error ? theme.danger : theme.textMuted }}
          variant="caption">
          {supportingText}
        </AppText>
      ) : null}

      <Modal
        animationType="fade"
        onRequestClose={close}
        transparent
        visible={open}>
        <View style={styles.modalRoot}>
          <Pressable
            accessibilityLabel="Seçim penceresini kapat"
            accessibilityRole="button"
            onPress={close}
            style={styles.backdrop}
          />
          <View accessibilityViewIsModal style={[styles.dialog, { backgroundColor: theme.surface }]}>
            <View style={styles.dialogHeader}>
              <AppText variant="heading">{label} seç</AppText>
              <Pressable
                accessibilityLabel="Kapat"
                accessibilityRole="button"
                hitSlop={12}
                onPress={close}>
                <AppText style={{ color: theme.primary }} variant="bodyStrong">
                  Kapat
                </AppText>
              </Pressable>
            </View>
            <TextInput
              accessibilityLabel={`${label} ara`}
              autoCapitalize="words"
              autoCorrect={false}
              onChangeText={setSearch}
              placeholder={searchPlaceholder}
              placeholderTextColor={theme.textMuted}
              selectionColor={theme.primary}
              style={[
                styles.search,
                typography.body,
                {
                  backgroundColor: theme.background,
                  borderColor: theme.border,
                  color: theme.text,
                },
              ]}
              value={search}
            />
            <FlatList
              data={filteredOptions}
              keyboardShouldPersistTaps="handled"
              keyExtractor={(option) => String(option.value)}
              ListEmptyComponent={
                <AppText muted style={styles.empty}>
                  {emptyMessage}
                </AppText>
              }
              renderItem={({ item }) => {
                const isSelected = item.value === value;
                return (
                  <Pressable
                    accessibilityRole="button"
                    accessibilityState={{ selected: isSelected }}
                    onPress={() => {
                      onChange(item.value);
                      close();
                    }}
                    style={({ pressed }) => [
                      styles.option,
                      { borderBottomColor: theme.border },
                      isSelected && { backgroundColor: theme.primarySoft },
                      pressed && styles.pressed,
                    ]}>
                    <AppText variant={isSelected ? 'bodyStrong' : 'body'}>
                      {item.label}
                    </AppText>
                    {isSelected ? (
                      <AppText style={{ color: theme.primary }} variant="bodyStrong">
                        Seçili
                      </AppText>
                    ) : null}
                  </Pressable>
                );
              }}
            />
          </View>
        </View>
      </Modal>
    </View>
  );
}

const styles = StyleSheet.create({
  backdrop: {
    backgroundColor: 'rgba(0, 0, 0, 0.48)',
    bottom: 0,
    left: 0,
    position: 'absolute',
    right: 0,
    top: 0,
  },
  dialog: {
    borderRadius: radii.lg,
    gap: spacing.md,
    maxHeight: '78%',
    maxWidth: layout.formMaxWidth,
    padding: spacing.lg,
    width: '100%',
  },
  dialogHeader: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  disabled: {
    opacity: 0.55,
  },
  empty: {
    paddingVertical: spacing.xl,
    textAlign: 'center',
  },
  field: {
    alignItems: 'center',
    borderRadius: radii.md,
    borderWidth: 1,
    flexDirection: 'row',
    justifyContent: 'space-between',
    minHeight: 52,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  modalRoot: {
    alignItems: 'center',
    flex: 1,
    justifyContent: 'center',
    padding: spacing.md,
  },
  option: {
    alignItems: 'center',
    borderBottomWidth: StyleSheet.hairlineWidth,
    flexDirection: 'row',
    justifyContent: 'space-between',
    minHeight: layout.tapTarget,
    paddingHorizontal: spacing.sm,
    paddingVertical: spacing.sm,
  },
  pressed: {
    opacity: 0.78,
  },
  search: {
    borderRadius: radii.md,
    borderWidth: 1,
    minHeight: 48,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  wrapper: {
    gap: spacing.xs,
    width: '100%',
  },
});
