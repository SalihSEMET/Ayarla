import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter, type Href } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { getQueueUnavailableReason, queuePeriodLabels } from '@/features/queue/queue-presentation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';
import { queueForegroundFreshness, refreshQueueQueriesAfterConflict } from '@/services/query/queue-query-freshness';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';

export function JoinQueueScreen() {
  const { businessId, serviceId } = useLocalSearchParams<{
    businessId: string;
    serviceId: string;
  }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const availabilityQueryKey = queryKeys.public.queueAvailability(businessId, serviceId);
  const customerQueuesQueryKey = queryKeys.customer.queues(queryScope);
  const availability = useQuery({
    ...queueForegroundFreshness,
    enabled: Boolean(businessId && serviceId),
    queryFn: ({ signal }) =>
      queueApi.getAvailability(businessId, serviceId, signal),
    queryKey: availabilityQueryKey,
  });
  const join = useMutation({
    mutationFn: () => queueApi.join(businessId, serviceId),
    onError: (error) => refreshQueueQueriesAfterConflict({
      error,
      queryClient,
      queryKeys: [availabilityQueryKey, customerQueuesQueryKey],
    }),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({
          exact: true,
          queryKey: customerQueuesQueryKey,
        }),
        queryClient.invalidateQueries({
          exact: true,
          queryKey: availabilityQueryKey,
        }),
      ]);
    },
  });

  return (
    <AppScreen>
      <AppTopBar
        backHref={businessId ? `/business/${businessId}` as Href : '/discover'}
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
              ? queuePeriodLabels[availability.data.period]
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
          {availability.data.windowStartsAtUtc && availability.data.windowEndsAtUtc ? (
            <AppText muted variant="caption">
              Katılım dönemi: {formatDateTime(availability.data.windowStartsAtUtc, availability.data.timeZoneId)} –{' '}
              {formatDateTime(availability.data.windowEndsAtUtc, availability.data.timeZoneId)}
            </AppText>
          ) : null}
          {!availability.data.canJoin ? (
            <AppText>{getQueueUnavailableReason(availability.data.unavailableReason)}</AppText>
          ) : null}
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
      {!join.data && availability.data ? (
        <AppButton
          disabled={!availability.data.canJoin || availability.isFetching}
          fullWidth
          label={
            availability.data.canJoin
              ? 'Sıraya katıl'
              : availability.data.unavailableReason === 'queue-full'
                ? 'Bu dönem dolu'
                : 'Katılım kapalı'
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
