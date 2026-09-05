import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { QueuePeriod } from '@/services/api/contracts';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';

const periodLabels: Record<QueuePeriod, string> = {
  [QueuePeriod.Daily]: 'Bugün',
  [QueuePeriod.Morning]: 'Sabah',
  [QueuePeriod.Afternoon]: 'Öğleden sonra',
};

export function JoinQueueScreen() {
  const { businessId, serviceId } = useLocalSearchParams<{
    businessId: string;
    serviceId: string;
  }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const availability = useQuery({
    enabled: Boolean(businessId && serviceId),
    queryFn: ({ signal }) =>
      queueApi.getAvailability(businessId, serviceId, signal),
    queryKey: queryKeys.public.queueAvailability(businessId, serviceId),
    refetchInterval: 10_000,
  });
  const join = useMutation({
    mutationFn: () => queueApi.join(businessId, serviceId),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({
          queryKey: queryKeys.customer.queues(queryScope),
        }),
        queryClient.invalidateQueries({
          queryKey: queryKeys.public.queueAvailability(businessId, serviceId),
        }),
      ]);
    },
  });

  return (
    <AppScreen>
      <AppTopBar
        actions={<AppButton label="Geri" onPress={() => router.back()} variant="ghost" />}
        eyebrow="Canlı sıra"
        title="Sıraya katıl"
      />
      <View style={styles.hero}>
        <SectionHeading
          description="Sıra numaran ve tahmini bekleme süren katıldıktan sonra anında oluşur."
          title="Randevusuz hizmet"
        />
      </View>

      {availability.isPending ? <LoadingState label="Sıra durumu yükleniyor…" /> : null}
      {availability.isError ? (
        <ErrorState
          message={
            availability.error instanceof ApiError
              ? availability.error.message
              : undefined
          }
          onRetry={() => void availability.refetch()}
        />
      ) : null}

      {availability.data ? (
        <AppCard style={styles.card}>
          <AppText variant="heading">
            {availability.data.period
              ? periodLabels[availability.data.period]
              : 'Sıra kapalı'}
          </AppText>
          {availability.data.isEnabled ? (
            <>
              <View style={styles.stats}>
                <View style={styles.stat}>
                  <AppText variant="display">
                    {availability.data.remainingCapacity}
                  </AppText>
                  <AppText muted variant="caption">Kalan kontenjan</AppText>
                </View>
                <View style={styles.stat}>
                  <AppText variant="display">
                    ~{availability.data.estimatedWaitMinutes}
                  </AppText>
                  <AppText muted variant="caption">Tahmini dakika</AppText>
                </View>
              </View>
              <AppText muted variant="caption">
                {availability.data.admittedCount}/{availability.data.capacity} kişi kabul edildi.
              </AppText>
            </>
          ) : (
            <AppText muted>Bu hizmet için canlı sıra şu anda kullanılmıyor.</AppText>
          )}
        </AppCard>
      ) : null}

      {join.data ? (
        <AppCard style={styles.card}>
          <AppText style={{ color: theme.primary }} variant="heading">
            Sıra numaran: {join.data.queueNumber}
          </AppText>
          <AppText>
            Önünde {join.data.peopleAhead} kişi var · yaklaşık{' '}
            {join.data.estimatedWaitMinutes} dakika
          </AppText>
          <AppButton
            label="Sıralarımı görüntüle"
            onPress={() => router.replace('/customer/appointments')}
            variant="secondary"
          />
        </AppCard>
      ) : null}
      {join.error instanceof ApiError ? (
        <AppText style={{ color: theme.danger }}>{join.error.message}</AppText>
      ) : null}
      {!join.data && availability.data?.isEnabled ? (
        <AppButton
          disabled={availability.data.remainingCapacity <= 0}
          fullWidth
          label={
            availability.data.remainingCapacity > 0
              ? 'Sıraya katıl'
              : 'Bu dönem dolu'
          }
          loading={join.isPending}
          onPress={() => join.mutate()}
        />
      ) : null}
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.md },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  stat: { flex: 1, gap: spacing.xxs, minWidth: 150 },
  stats: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.lg },
});
