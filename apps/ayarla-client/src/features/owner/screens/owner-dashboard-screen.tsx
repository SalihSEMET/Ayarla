import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { QueueOperationsPanel } from '@/features/queue/components/queue-operations-panel';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import {
  AppointmentStatus,
  type TenantAppointment,
} from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateTime, getLocalDateKey } from '@/utils/formatters';

import { MetricCard } from '../components/metric-card';

const endDateInitial = getLocalDateKey();
const startDateValue = new Date();
startDateValue.setDate(startDateValue.getDate() - 29);
const startDateInitial = getLocalDateKey(startDateValue);

const appointmentStatuses = {
  [AppointmentStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [AppointmentStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [AppointmentStatus.Completed]: { label: 'Tamamlandı', tone: 'info' },
  [AppointmentStatus.Canceled]: { label: 'İptal', tone: 'danger' },
  [AppointmentStatus.NoShow]: { label: 'Gelmedi', tone: 'neutral' },
} as const;

const transitionLabels = {
  [AppointmentStatus.Approved]: 'Onayla',
  [AppointmentStatus.Completed]: 'Tamamlandı',
  [AppointmentStatus.Canceled]: 'İptal et',
  [AppointmentStatus.NoShow]: 'Gelmedi',
} as const;

type TransitionStatus = keyof typeof transitionLabels;

function allowedTransitions(status: AppointmentStatus): TransitionStatus[] {
  if (status === AppointmentStatus.Pending) {
    return [AppointmentStatus.Approved, AppointmentStatus.Canceled];
  }
  if (status === AppointmentStatus.Approved) {
    return [
      AppointmentStatus.Completed,
      AppointmentStatus.Canceled,
      AppointmentStatus.NoShow,
    ];
  }
  return [];
}

export function OwnerDashboardScreen() {
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [startDate, setStartDate] = useState(startDateInitial);
  const [endDate, setEndDate] = useState(endDateInitial);
  const [pendingTransition, setPendingTransition] = useState<{
    appointment: TenantAppointment;
    status: TransitionStatus;
  } | null>(null);
  const validRange =
    /^\d{4}-\d{2}-\d{2}$/.test(startDate) &&
    /^\d{4}-\d{2}-\d{2}$/.test(endDate) &&
    startDate <= endDate;
  const stats = useQuery({
    enabled: validRange,
    queryFn: ({ signal }) => ownerApi.getStats(startDate, endDate, signal),
    queryKey: queryKeys.owner.stats.range(queryScope, startDate, endDate),
  });
  const performance = useQuery({
    enabled: validRange,
    queryFn: ({ signal }) =>
      ownerApi.getPerformance(startDate, endDate, signal),
    queryKey: queryKeys.owner.performance.range(
      queryScope,
      startDate,
      endDate,
    ),
  });
  const appointments = useQuery({
    queryFn: ({ signal }) => ownerApi.getAppointments(signal),
    queryKey: queryKeys.owner.appointments(queryScope),
  });
  const updateStatus = useMutation({
    mutationFn: ({ appointment, status }: NonNullable<typeof pendingTransition>) =>
      ownerApi.updateAppointmentStatus(appointment.id, status),
    onSuccess: async () => {
      setPendingTransition(null);
      await Promise.all([
        queryClient.invalidateQueries({
          queryKey: queryKeys.owner.appointments(queryScope),
        }),
        queryClient.invalidateQueries({
          queryKey: queryKeys.owner.stats.all(queryScope),
        }),
        queryClient.invalidateQueries({
          queryKey: queryKeys.owner.performance.all(queryScope),
        }),
      ]);
    },
  });

  const transitionError =
    updateStatus.error instanceof ApiError ? updateStatus.error.message : null;

  return (
    <AppScreen>
      <AppTopBar eyebrow="İşletme yöneticisi" title="Kontrol merkezi" />
      <View style={styles.hero}>
        <SectionHeading
          description="Randevular, gelir ve ekip performansı tek görünümde."
          title="İşletmenin nabzı"
        />
        <View style={styles.rangeRow}>
          <View style={styles.rangeField}>
            <AppTextField
              helperText="YYYY-AA-GG"
              label="Başlangıç"
              onChangeText={setStartDate}
              value={startDate}
            />
          </View>
          <View style={styles.rangeField}>
            <AppTextField
              helperText="YYYY-AA-GG"
              label="Bitiş"
              onChangeText={setEndDate}
              value={endDate}
            />
          </View>
        </View>
        {!validRange ? (
          <AppText style={{ color: theme.danger }} variant="caption">
            Geçerli bir tarih aralığı gir.
          </AppText>
        ) : null}
      </View>

      {stats.isPending ? <LoadingState label="Özet hesaplanıyor…" /> : null}
      {stats.isError ? (
        <ErrorState
          message={stats.error instanceof ApiError ? stats.error.message : undefined}
          onRetry={() => void stats.refetch()}
        />
      ) : null}
      {stats.data ? (
        <View style={styles.metrics}>
          <MetricCard label="Toplam gelir" value={formatCurrency(stats.data.totalRevenue)} />
          <MetricCard label="Randevu" value={String(stats.data.totalAppointments)} />
          <MetricCard label="Tamamlanan" value={String(stats.data.completedAppointments)} />
          <MetricCard label="İptal" value={String(stats.data.canceledAppointments)} />
        </View>
      ) : null}

      <QueueOperationsPanel />

      <View style={styles.section}>
        <SectionHeading title="Çalışan performansı" />
        {performance.isPending ? <LoadingState label="Performans yükleniyor…" /> : null}
        {performance.data?.length === 0 ? (
          <AppText muted>Bu aralıkta çalışan performansı oluşmadı.</AppText>
        ) : null}
        {performance.data?.map((item) => (
          <AppCard key={item.employeeName} style={styles.performanceRow}>
            <View style={styles.grow}>
              <AppText variant="bodyStrong">{item.employeeName}</AppText>
              <AppText muted variant="caption">
                {item.appointmentCount} randevu
              </AppText>
            </View>
            <AppText variant="bodyStrong">{formatCurrency(item.revenueGenerated)}</AppText>
          </AppCard>
        ))}
      </View>

      <View style={styles.section}>
        <SectionHeading
          description="Geçerli durum geçişleri backend kurallarıyla birebir sınırlandırılır."
          title="Randevular"
        />
        {appointments.isPending ? <LoadingState label="Randevular yükleniyor…" /> : null}
        {appointments.isError ? (
          <ErrorState
            message={
              appointments.error instanceof ApiError
                ? appointments.error.message
                : undefined
            }
            onRetry={() => void appointments.refetch()}
          />
        ) : null}
        {appointments.data?.length === 0 ? (
          <EmptyState
            description="Müşteriler randevu aldığında burada görünecek."
            title="Henüz randevu yok"
          />
        ) : null}
        {transitionError ? <ErrorState message={transitionError} /> : null}
        {appointments.data?.map((appointment) => {
          const status = appointmentStatuses[appointment.status];
          const transitions = allowedTransitions(appointment.status);
          const isConfirming = pendingTransition?.appointment.id === appointment.id;
          return (
            <AppCard key={appointment.id} style={styles.appointmentCard}>
              <View style={styles.appointmentHeading}>
                <View style={styles.grow}>
                  <AppText variant="heading">{appointment.customerName}</AppText>
                  <AppText muted variant="caption">
                    {appointment.serviceName} · {appointment.employeeName}
                  </AppText>
                </View>
                <StatusPill label={status.label} tone={status.tone} />
              </View>
              <AppText variant="bodyStrong">{formatDateTime(appointment.startAtUtc)}</AppText>
              <AppText muted variant="caption">
                {formatCurrency(appointment.totalPrice)}
                {appointment.customerNote ? ` · Not: ${appointment.customerNote}` : ''}
              </AppText>
              {isConfirming && pendingTransition ? (
                <View style={styles.confirmation}>
                  <AppText variant="bodyStrong">
                    Durumu “{transitionLabels[pendingTransition.status]}” olarak değiştir?
                  </AppText>
                  <View style={styles.actions}>
                    <AppButton
                      label="Vazgeç"
                      onPress={() => setPendingTransition(null)}
                      variant="ghost"
                    />
                    <AppButton
                      label="Onayla"
                      loading={updateStatus.isPending}
                      onPress={() => updateStatus.mutate(pendingTransition)}
                      variant={
                        pendingTransition.status === AppointmentStatus.Canceled
                          ? 'danger'
                          : 'primary'
                      }
                    />
                  </View>
                </View>
              ) : (
                <View style={styles.actions}>
                  {transitions.map((nextStatus) => (
                    <AppButton
                      key={nextStatus}
                      label={transitionLabels[nextStatus]}
                      onPress={() =>
                        setPendingTransition({ appointment, status: nextStatus })
                      }
                      variant={
                        nextStatus === AppointmentStatus.Canceled ? 'ghost' : 'secondary'
                      }
                    />
                  ))}
                </View>
              )}
            </AppCard>
          );
        })}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  appointmentCard: { gap: spacing.md },
  appointmentHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  confirmation: { gap: spacing.sm },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  hero: { gap: spacing.lg, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  performanceRow: { alignItems: 'center', flexDirection: 'row', gap: spacing.md },
  rangeField: { minWidth: 200 },
  rangeRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
});
