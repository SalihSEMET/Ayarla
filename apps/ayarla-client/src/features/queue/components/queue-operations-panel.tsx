import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import {
  isActiveQueueStatus,
  queuePeriodLabels,
  queueStatusDetails,
} from '@/features/queue/queue-presentation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import {
  type StaffQueueEntry,
  QueueEntryStatus,
} from '@/services/api/contracts';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';
import {
  queueForegroundFreshness,
  refreshQueueQueriesAfterConflict,
} from '@/services/query/queue-query-freshness';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';
import { isValidDateKey } from '@/utils/input-values';

type QueueOperation = {
  action: 'call' | 'complete' | 'start' | 'recall' | 'no-show' | 'return';
  id: string;
};

export function QueueOperationsPanel({ date }: { date?: string }) {
  const theme = useAppTheme();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const entriesQueryKey = queryKeys.queue.staffEntries.byDate(queryScope, date ?? 'today');
  const entries = useQuery({
    ...queueForegroundFreshness,
    enabled: !date || isValidDateKey(date),
    queryFn: ({ signal }) => queueApi.getStaffEntries(date, signal),
    queryKey: entriesQueryKey,
  });
  const operation = useMutation({
    mutationFn: ({ action, id }: QueueOperation) => {
      if (action === 'call') return queueApi.callNext(id);
      if (action === 'start') return queueApi.startService(id);
      if (action === 'recall') return queueApi.recall(id);
      if (action === 'no-show') return queueApi.markNoShow(id);
      if (action === 'return') return queueApi.returnToQueue(id);
      return queueApi.completeService(id);
    },
    onError: (error) => refreshQueueQueriesAfterConflict({
      error,
      queryClient,
      queryKeys: [entriesQueryKey],
    }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: queryKeys.queue.staffEntries.all(queryScope),
      });
    },
  });

  const activeEntries =
    entries.data?.filter((entry) =>
      isActiveQueueStatus(entry.status),
    ) ?? [];
  const historyEntries = entries.data?.filter((entry) => !isActiveQueueStatus(entry.status)) ?? [];
  const serviceGroups = Array.from(
    activeEntries.reduce((groups, entry) => {
      const group = groups.get(entry.employeeServiceId) ?? [];
      group.push(entry);
      groups.set(entry.employeeServiceId, group);
      return groups;
    }, new Map<string, StaffQueueEntry[]>()),
  );
  const error =
    entries.error instanceof ApiError
      ? entries.error
      : operation.error instanceof ApiError
        ? operation.error
        : null;

  return (
    <View style={styles.section}>
      <SectionHeading
        description="Çağrılan müşteriyi tekrar çağırabilir, sıranın sonuna alabilir veya gelmedi olarak kapatabilirsin. Çağrı süresi dolunca kayıt otomatik olarak kapanır."
        title="Canlı sıra yönetimi"
      />
      {entries.isPending ? <LoadingState label="Canlı sıralar yükleniyor…" /> : null}
      {error ? <ErrorState message={error.message} /> : null}
      {entries.data?.length === 0 ? (
        <AppText muted>Bu tarih için sıraya katılmış müşteri yok.</AppText>
      ) : null}

      {serviceGroups.map(([serviceId, group]) => {
        const waiting = group.filter((entry) => entry.status === QueueEntryStatus.Waiting);
        const current = group.find(
          (entry) =>
            entry.status === QueueEntryStatus.Called ||
            entry.status === QueueEntryStatus.Serving,
        );
        const first = group[0];
        if (!first) return null;
        const employeeHasCurrent = activeEntries.some((entry) =>
          entry.employeeId === first.employeeId &&
          [QueueEntryStatus.Called, QueueEntryStatus.Serving].includes(entry.status),
        );
        return (
          <AppCard key={serviceId} style={styles.serviceCard}>
            <View style={styles.heading}>
              <View style={styles.grow}>
                <AppText variant="heading">{first.serviceName}</AppText>
                <AppText muted variant="caption">
                  {first.employeeName} · {queuePeriodLabels[first.period]} · {waiting.length} kişi bekliyor
                </AppText>
              </View>
              <AppButton
                disabled={operation.isPending || employeeHasCurrent || waiting.length === 0}
                label={current ? 'Aktif müşteri var' : employeeHasCurrent ? 'Çalışan başka hizmette' : 'Sıradakini çağır'}
                loading={
                  operation.isPending &&
                  operation.variables?.action === 'call' &&
                  operation.variables.id === serviceId
                }
                onPress={() => operation.mutate({ action: 'call', id: serviceId })}
              />
            </View>
            {group.map((entry) => {
              const status = queueStatusDetails[entry.status];
              return (
                <View key={entry.id} style={[styles.entryRow, { borderTopColor: theme.border }]}>
                  <AppText variant="display">#{entry.queueNumber}</AppText>
                  <View style={styles.grow}>
                    <AppText variant="bodyStrong">{entry.customerName}</AppText>
                    <AppText muted variant="caption">
                      {queuePeriodLabels[entry.period]}
                    </AppText>
                    {entry.calledExpiresAtUtc && entry.status === QueueEntryStatus.Called ? (
                      <AppText muted variant="caption">
                        Çağrıya geliş için son zaman: {formatDateTime(entry.calledExpiresAtUtc, entry.timeZoneId)}
                      </AppText>
                    ) : null}
                    {entry.windowEndsAtUtc ? (
                      <AppText muted variant="caption">
                        Sıra döneminin bitişi: {formatDateTime(entry.windowEndsAtUtc, entry.timeZoneId)}
                      </AppText>
                    ) : null}
                  </View>
                  <StatusPill label={status.label} tone={status.tone} />
                  {entry.canStart ? (
                    <AppButton
                      disabled={operation.isPending}
                      label="Hizmeti başlat"
                      loading={
                        operation.isPending && operation.variables?.id === entry.id && operation.variables.action === 'start'
                      }
                      onPress={() => operation.mutate({ action: 'start', id: entry.id })}
                      variant="secondary"
                    />
                  ) : null}
                  {entry.canComplete ? (
                    <AppButton
                      disabled={operation.isPending}
                      label="Tamamla"
                      loading={
                        operation.isPending && operation.variables?.id === entry.id && operation.variables.action === 'complete'
                      }
                      onPress={() => operation.mutate({ action: 'complete', id: entry.id })}
                    />
                  ) : null}
                  {entry.canRecall ? (
                    <AppButton
                      disabled={operation.isPending}
                      label="Tekrar çağır"
                      loading={operation.isPending && operation.variables?.id === entry.id && operation.variables.action === 'recall'}
                      onPress={() => operation.mutate({ action: 'recall', id: entry.id })}
                      variant="secondary"
                    />
                  ) : null}
                  {entry.canReturnToQueue ? (
                    <AppButton
                      disabled={operation.isPending}
                      label="Sıranın sonuna al"
                      loading={operation.isPending && operation.variables?.id === entry.id && operation.variables.action === 'return'}
                      onPress={() => operation.mutate({ action: 'return', id: entry.id })}
                      variant="secondary"
                    />
                  ) : null}
                  {entry.canMarkNoShow ? (
                    <AppButton
                      disabled={operation.isPending}
                      label="Gelmedi"
                      loading={operation.isPending && operation.variables?.id === entry.id && operation.variables.action === 'no-show'}
                      onPress={() => operation.mutate({ action: 'no-show', id: entry.id })}
                      variant="danger"
                    />
                  ) : null}
                </View>
              );
            })}
          </AppCard>
        );
      })}
      {historyEntries.length ? (
        <AppCard style={styles.serviceCard}>
          <AppText variant="bodyStrong">Kapanan sıralar</AppText>
          {historyEntries.map((entry) => (
            <View key={entry.id} style={[styles.entryRow, { borderTopColor: theme.border }]}>
              <AppText variant="bodyStrong">#{entry.queueNumber}</AppText>
              <View style={styles.grow}>
                <AppText>{entry.customerName}</AppText>
                <AppText muted variant="caption">
                  {entry.serviceName} · {entry.employeeName} · {queuePeriodLabels[entry.period]}
                </AppText>
              </View>
              <StatusPill {...queueStatusDetails[entry.status]} />
            </View>
          ))}
        </AppCard>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  entryRow: {
    alignItems: 'center',
    borderTopWidth: 1,
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    paddingTop: spacing.md,
  },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  heading: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  serviceCard: { gap: spacing.md },
});
