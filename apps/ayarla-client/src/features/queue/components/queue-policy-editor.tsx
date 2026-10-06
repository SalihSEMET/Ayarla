import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { QueueCapacityMode } from '@/services/api/contracts';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { isValidTimeKey } from '@/utils/input-values';

export function QueuePolicyEditor({
  employeeServiceId,
}: {
  employeeServiceId: string;
}) {
  const theme = useAppTheme();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const [expanded, setExpanded] = useState(false);
  const [mode, setMode] = useState<QueueCapacityMode | null>(null);
  const [dailyQuota, setDailyQuota] = useState<string | null>(null);
  const [morningQuota, setMorningQuota] = useState<string | null>(null);
  const [afternoonQuota, setAfternoonQuota] = useState<string | null>(null);
  const [afternoonStartsAt, setAfternoonStartsAt] = useState<string | null>(null);
  const policy = useQuery({
    enabled: expanded,
    queryFn: ({ signal }) => queueApi.getPolicy(employeeServiceId, signal),
    queryKey: queryKeys.queue.policy.byService(queryScope, employeeServiceId),
  });

  const selectedMode = mode ?? policy.data?.capacityMode ?? QueueCapacityMode.Daily;
  const dailyQuotaValue = dailyQuota ?? String(policy.data?.dailyQuota ?? 20);
  const morningQuotaValue = morningQuota ?? String(policy.data?.morningQuota ?? 10);
  const afternoonQuotaValue =
    afternoonQuota ?? String(policy.data?.afternoonQuota ?? 10);
  const afternoonStartsAtValue =
    afternoonStartsAt ?? policy.data?.afternoonStartsAt?.slice(0, 5) ?? '13:00';

  const configure = useMutation({
    mutationFn: () =>
      queueApi.configurePolicy(
        selectedMode === QueueCapacityMode.Daily
          ? {
              capacityMode: selectedMode,
              dailyQuota: Number(dailyQuotaValue),
              employeeServiceId,
            }
          : {
              afternoonQuota: Number(afternoonQuotaValue),
              afternoonStartsAt: `${afternoonStartsAtValue}:00`,
              capacityMode: selectedMode,
              employeeServiceId,
              morningQuota: Number(morningQuotaValue),
            },
      ),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: queryKeys.queue.policy.byService(queryScope, employeeServiceId),
      });
    },
  });
  const disable = useMutation({
    mutationFn: () => queueApi.disablePolicy(employeeServiceId),
    onSuccess: async () => {
      setMode(null);
      setDailyQuota(null);
      setMorningQuota(null);
      setAfternoonQuota(null);
      setAfternoonStartsAt(null);
      await queryClient.invalidateQueries({
        queryKey: queryKeys.queue.policy.byService(queryScope, employeeServiceId),
      });
    },
  });

  const quotaValid = (value: string) =>
    Number.isInteger(Number(value)) && Number(value) >= 1 && Number(value) <= 1000;
  const valid =
    selectedMode === QueueCapacityMode.Daily
      ? quotaValid(dailyQuotaValue)
      : quotaValid(morningQuotaValue) &&
        quotaValid(afternoonQuotaValue) &&
        isValidTimeKey(afternoonStartsAtValue) && afternoonStartsAtValue >= '10:00' && afternoonStartsAtValue <= '18:00';
  const error = [policy.error, configure.error, disable.error].find(
    (item) => item instanceof ApiError,
  ) as ApiError | undefined;

  if (!expanded) {
    return (
      <AppButton
        label="Canlı sırayı ayarla"
        onPress={() => setExpanded(true)}
        variant="secondary"
      />
    );
  }

  return (
    <View style={[styles.editor, { borderColor: theme.border }]}>
      <View style={styles.heading}>
        <View style={styles.grow}>
          <AppText variant="bodyStrong">Canlı sıra kotası</AppText>
          <AppText muted variant="caption">
            {policy.data
              ? 'Müşteriler bu hizmet için sıraya katılabilir.'
              : 'Henüz etkin değil. Bir kota kaydederek başlat.'}
          </AppText>
        </View>
        <AppButton label="Kapat" onPress={() => setExpanded(false)} variant="ghost" />
      </View>

      <AppText muted variant="caption">
        Günlük kota, işletme ve çalışanın ortak çalışma saatlerinde geçerlidir.
        Sabah sırası öğleden sonra başlangıcında kapanır; öğleden sonra ayrı bir
        kota ve sıra başlar. Bekleyen ve çağrılan kayıtlar dönem bitince kapanır.
      </AppText>

      <View style={styles.modeRow}>
        {[
          { label: 'Tek günlük kota', value: QueueCapacityMode.Daily },
          { label: 'Sabah / öğleden sonra', value: QueueCapacityMode.SplitDay },
        ].map((option) => {
          const selected = selectedMode === option.value;
          return (
            <Pressable
              accessibilityRole="button"
              key={option.value}
              accessibilityState={{ selected }}
              onPress={() => setMode(option.value)}
              style={[
                styles.modeButton,
                {
                  backgroundColor: selected ? theme.primary : theme.surface,
                  borderColor: selected ? theme.primary : theme.border,
                },
              ]}>
              <AppText
                style={{ color: selected ? theme.onPrimary : theme.text }}
                variant="caption">
                {option.label}
              </AppText>
            </Pressable>
          );
        })}
      </View>

      {selectedMode === QueueCapacityMode.Daily ? (
        <AppTextField
          keyboardType="number-pad"
          label="Günlük müşteri kotası"
          onChangeText={setDailyQuota}
          value={dailyQuotaValue}
        />
      ) : (
        <View style={styles.fields}>
          <View style={styles.field}>
            <AppTextField
              keyboardType="number-pad"
              label="Sabah kotası"
              onChangeText={setMorningQuota}
              value={morningQuotaValue}
            />
          </View>
          <View style={styles.field}>
            <AppTextField
              keyboardType="number-pad"
              label="Öğleden sonra kotası"
              onChangeText={setAfternoonQuota}
              value={afternoonQuotaValue}
            />
          </View>
          <View style={styles.field}>
            <AppDateTimeField mode="time"
              helperText="10:00–18:00 arasında"
              label="Öğleden sonra başlangıcı"
              onChangeText={setAfternoonStartsAt}
              value={afternoonStartsAtValue}
            />
          </View>
        </View>
      )}
      {policy.isPending ? <AppText muted>Mevcut ayar yükleniyor…</AppText> : null}
      {error ? <AppText style={{ color: theme.danger }}>{error.message}</AppText> : null}
      {configure.isSuccess ? (
        <AppText style={{ color: theme.primary }}>Canlı sıra ayarı kaydedildi.</AppText>
      ) : null}
      <View style={styles.actions}>
        {policy.data ? (
          <AppButton
            label="Canlı sırayı kapat"
            loading={disable.isPending}
            onPress={() => disable.mutate()}
            variant="danger"
          />
        ) : null}
        <AppButton
          disabled={!valid || policy.isPending}
          label="Kotayı kaydet"
          loading={configure.isPending}
          onPress={() => configure.mutate()}
        />
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  editor: {
    borderRadius: radii.md,
    borderWidth: 1,
    gap: spacing.md,
    padding: spacing.md,
  },
  field: { flex: 1, minWidth: 150 },
  fields: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  heading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  modeButton: {
    borderRadius: radii.md,
    borderWidth: 1,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  modeRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
});
