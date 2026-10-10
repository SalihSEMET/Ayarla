import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { CursorPageControls } from '@/components/ui/cursor-page-controls';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import {
  getAppointmentActionLabel,
  getAppointmentReasonLabel,
  getAppointmentStatusPresentation,
  isDestructiveAppointmentAction,
} from '@/features/appointments/appointment-presentation';
import { AppointmentTransitionConfirmation } from '@/features/appointments/components/appointment-transition-confirmation';
import { QueueOperationsPanel } from '@/features/queue/components/queue-operations-panel';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useBusinessDate } from '@/hooks/use-business-date';
import { ApiError } from '@/services/api/api-client';
import {
  AppointmentStatus,
  type AppointmentLifecycleAction,
  type TenantAppointment,
} from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';
import {
  appointmentForegroundFreshness,
  refreshAppointmentQueryAfterConflict,
} from '@/services/query/appointment-query-freshness';
import { queryKeys } from '@/services/query/query-keys';
import { useCursorList } from '@/services/query/use-cursor-list';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateTime } from '@/utils/formatters';
import { isValidDateKey } from '@/utils/input-values';

import { BusinessPublicationStatus } from '../components/business-publication-status';
import { MetricCard } from '../components/metric-card';

export function OwnerDashboardScreen() {
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [startDate, setStartDate, timeZoneId] = useBusinessDate(-29);
  const [endDate, setEndDate] = useBusinessDate();
  const [pendingTransition, setPendingTransition] = useState<{
    appointment: TenantAppointment;
    action: AppointmentLifecycleAction;
  } | null>(null);
  const [transitionReason, setTransitionReason] = useState('');
  const validRange =
    isValidDateKey(startDate) &&
    isValidDateKey(endDate) &&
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
  const appointments = useCursorList({
    ...appointmentForegroundFreshness,
    queryFn: (cursor, signal) => ownerApi.getAppointmentsPage(cursor, signal),
    queryKey: queryKeys.owner.appointments(queryScope),
  });
  const transitionAppointment = useMutation({
    mutationFn: ({
      action,
      appointment,
      reason,
    }: NonNullable<typeof pendingTransition> & { reason?: string }) =>
      ownerApi.transitionAppointment(appointment.id, action, reason),
    onError: async (error) => {
      const refreshed = await refreshAppointmentQueryAfterConflict({
        error,
        queryClient,
        queryKey: appointments.pageQueryKey,
      });
      if (refreshed) {
        setPendingTransition(null);
        setTransitionReason('');
      }
    },
    onSuccess: async () => {
      setPendingTransition(null);
      setTransitionReason('');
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
    transitionAppointment.error instanceof ApiError
      ? transitionAppointment.error.message
      : null;

  return (
    <AppScreen>
      <AppTopBar eyebrow="İşletme yöneticisi" title="Kontrol merkezi" />
      <BusinessPublicationStatus />
      <View style={styles.hero}>
        <SectionHeading
          description="Randevular, gelir ve ekip performansı tek görünümde."
          title="İşletmenin nabzı"
        />
        <View style={styles.rangeRow}>
          <View style={styles.rangeField}>
            <AppDateTimeField
              label="Başlangıç"
              helperText={`${timeZoneId} · işletme yerel tarihi`}
              onChangeText={setStartDate}
              value={startDate}
            />
          </View>
          <View style={styles.rangeField}>
            <AppDateTimeField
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
        {performance.isError ? (
          <ErrorState
            message={performance.error instanceof ApiError ? performance.error.message : undefined}
            onRetry={() => void performance.refetch()}
          />
        ) : null}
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
          const status = getAppointmentStatusPresentation(appointment.status);
          const actions = appointment.allowedActions ?? [];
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
              <AppText variant="bodyStrong">{formatDateTime(appointment.startAtUtc, appointment.timeZoneId)}</AppText>
              <AppText muted variant="caption">
                {appointment.totalPrice !== null ? formatCurrency(appointment.totalPrice) : 'Fiyat görüntüleme yetkisi yok'}
                {appointment.customerNote ? ` · Not: ${appointment.customerNote}` : ''}
              </AppText>
              <AppText muted variant="caption">
                {getAppointmentReasonLabel(appointment.statusReason)} ·{' '}
                {formatDateTime(appointment.statusChangedAtUtc, appointment.timeZoneId)}
              </AppText>
              {appointment.statusReasonNote ? (
                <AppText variant="caption">Neden: {appointment.statusReasonNote}</AppText>
              ) : null}
              {appointment.status === AppointmentStatus.Pending ? (
                <AppText muted variant="caption">
                  Onay son zamanı: {formatDateTime(appointment.approvalDeadlineAtUtc, appointment.timeZoneId)}
                </AppText>
              ) : null}
              {isConfirming && pendingTransition ? (
                <AppointmentTransitionConfirmation
                  action={pendingTransition.action}
                  loading={transitionAppointment.isPending}
                  onCancel={() => {
                    setPendingTransition(null);
                    setTransitionReason('');
                  }}
                  onConfirm={() => {
                    const reason = transitionReason.trim();
                    transitionAppointment.mutate({
                      ...pendingTransition,
                      ...(reason ? { reason } : {}),
                    });
                  }}
                  onReasonChange={setTransitionReason}
                  reason={transitionReason}
                />
              ) : (
                <View style={styles.actions}>
                  {actions.map((action) => (
                    <AppButton
                      key={action}
                      label={getAppointmentActionLabel(action)}
                      onPress={() => {
                        setTransitionReason('');
                        setPendingTransition({ action, appointment });
                      }}
                      variant={isDestructiveAppointmentAction(action) ? 'ghost' : 'secondary'}
                    />
                  ))}
                </View>
              )}
            </AppCard>
          );
        })}
        <CursorPageControls list={appointments} />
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
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  hero: { gap: spacing.lg, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  performanceRow: { alignItems: 'center', flexDirection: 'row', gap: spacing.md },
  rangeField: { minWidth: 200 },
  rangeRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
});
