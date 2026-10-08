import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import {
  getAppointmentReasonLabel,
  getAppointmentStatusPresentation,
  isActiveAppointmentStatus,
} from '@/features/appointments/appointment-presentation';
import { AppointmentTransitionConfirmation } from '@/features/appointments/components/appointment-transition-confirmation';
import { reservationPath } from '@/features/marketplace/navigation';
import { AppointmentReschedule, CalendarExportButton } from '@/features/operations/components/appointment-tools';
import { isActiveQueueStatus, queuePeriodLabels, queueStatusDetails } from '@/features/queue/queue-presentation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import {
  AppointmentLifecycleAction,
  AppointmentStatus,
  type CustomerAppointment,
  type QueueEntry,
  QueueEntryStatus,
} from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { queueApi } from '@/services/api/queue-api';
import {
  appointmentForegroundFreshness,
  refreshAppointmentQueryAfterConflict,
} from '@/services/query/appointment-query-freshness';
import { queryKeys } from '@/services/query/query-keys';
import { queueForegroundFreshness, refreshQueueQueriesAfterConflict } from '@/services/query/queue-query-freshness';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

function QueueCard({
  canceling,
  entry,
  onCancel,
}: {
  canceling: boolean;
  entry: QueueEntry;
  onCancel: () => void;
}) {
  const status = queueStatusDetails[entry.status];
  return (
    <AppCard style={styles.card}>
      <View style={styles.cardHeading}>
        <View style={styles.grow}>
          <AppText variant="heading">{entry.businessName}</AppText>
          <AppText muted variant="caption">
            {entry.serviceName} · {entry.employeeName}
          </AppText>
        </View>
        <StatusPill label={status.label} tone={status.tone} />
      </View>
      <View style={styles.queueNumberRow}>
        <AppText variant="display">#{entry.queueNumber}</AppText>
        <View style={styles.grow}>
          <AppText variant="bodyStrong">{queuePeriodLabels[entry.period]}</AppText>
          {entry.status === QueueEntryStatus.Waiting ? (
            <AppText muted variant="caption">
              Önünde {entry.peopleAhead} kişi · yaklaşık {entry.estimatedWaitMinutes} dk
            </AppText>
          ) : null}
          {entry.status === QueueEntryStatus.Called && entry.calledExpiresAtUtc ? (
            <AppText variant="caption">
              Lütfen hizmet noktasına git. Çağrıya geliş için son zaman: {formatDateTime(entry.calledExpiresAtUtc, entry.timeZoneId)}
            </AppText>
          ) : null}
          {isActiveQueueStatus(entry.status) && entry.windowEndsAtUtc ? (
            <AppText muted variant="caption">
              Sıra döneminin bitişi: {formatDateTime(entry.windowEndsAtUtc, entry.timeZoneId)}
            </AppText>
          ) : null}
          {entry.status === QueueEntryStatus.Expired && entry.expiredAtUtc ? (
            <AppText muted variant="caption">Dönem kapandı: {formatDateTime(entry.expiredAtUtc, entry.timeZoneId)}</AppText>
          ) : null}
          {entry.status === QueueEntryStatus.NoShow && entry.noShowAtUtc ? (
            <AppText muted variant="caption">Çağrı kapandı: {formatDateTime(entry.noShowAtUtc, entry.timeZoneId)}</AppText>
          ) : null}
        </View>
      </View>
      {entry.canCancel ? (
        <AppButton
          label="Sıradan ayrıl"
          loading={canceling}
          onPress={onCancel}
          variant="ghost"
        />
      ) : null}
    </AppCard>
  );
}

function AppointmentCard({
  appointment,
  canceling,
  confirming,
  onCancel,
  onConfirm,
  onReasonChange,
  onReview,
  reason,
}: {
  appointment: CustomerAppointment;
  canceling: boolean;
  confirming: boolean;
  onCancel: () => void;
  onConfirm: () => void;
  onReasonChange: (reason: string) => void;
  onReview: () => void;
  reason: string;
}) {
  const status = getAppointmentStatusPresentation(appointment.status);
  const router = useRouter();

  return (
    <AppCard style={styles.card}>
      <View style={styles.cardHeading}>
        <View style={styles.grow}>
          <AppText variant="heading">{appointment.businessName}</AppText>
          <AppText muted variant="caption">
            {appointment.serviceName} · {appointment.employeeName}
          </AppText>
        </View>
        <StatusPill label={status.label} tone={status.tone} />
      </View>
      <View style={styles.details}>
        <AppText variant="bodyStrong">{formatDateTime(appointment.startAtUtc, appointment.timeZoneId)}</AppText>
        <AppText muted>{formatCurrency(appointment.totalPrice)}</AppText>
        {appointment.customerNote ? (
          <AppText muted variant="caption">
            Not: {appointment.customerNote}
          </AppText>
        ) : null}
        <AppText muted variant="caption">
          {getAppointmentReasonLabel(appointment.statusReason)} ·{' '}
          {formatDateTime(appointment.statusChangedAtUtc, appointment.timeZoneId)}
        </AppText>
        {appointment.statusReasonNote ? (
          <AppText variant="caption">Neden: {appointment.statusReasonNote}</AppText>
        ) : null}
        {appointment.status === AppointmentStatus.Pending ? (
          <AppText muted variant="caption">
            İşletme onayı için son zaman: {formatDateTime(appointment.approvalDeadlineAtUtc, appointment.timeZoneId)}
          </AppText>
        ) : null}
        {appointment.canCancel ? (
          <AppText muted variant="caption">
            Online iptal için son zaman: {formatDateTime(appointment.cancelUntilUtc, appointment.timeZoneId)}
          </AppText>
        ) : null}
      </View>
      {confirming ? (
        <AppointmentTransitionConfirmation
          action={AppointmentLifecycleAction.Cancel}
          loading={canceling}
          onCancel={onCancel}
          onConfirm={onConfirm}
          onReasonChange={onReasonChange}
          reason={reason}
        />
      ) : null}
      {!confirming && appointment.canCancel ? (
        <AppButton label="Randevuyu iptal et" onPress={onCancel} variant="ghost" />
      ) : null}
      {appointment.canReview ? (
        <AppButton label="Değerlendir" onPress={onReview} variant="secondary" />
      ) : null}
      {appointment.canReschedule && appointment.version ? <AppointmentReschedule key={`${appointment.appointmentId}:${appointment.version}`} id={appointment.appointmentId} version={appointment.version} zone={appointment.timeZoneId ?? 'Europe/Istanbul'} customer /> : null}
      <CalendarExportButton id={appointment.appointmentId} customer />
      <AppButton label="Aynı hizmetten yeniden randevu al" variant="secondary" onPress={() => router.push(reservationPath(appointment.businessId, appointment.employeeId, appointment.employeeServiceId))} />
    </AppCard>
  );
}

export function CustomerAppointmentsScreen() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [cancellationReason, setCancellationReason] = useState('');
  const appointments = useQuery({
    ...appointmentForegroundFreshness,
    queryFn: ({ signal }) => customerApi.getAppointments(signal),
    queryKey: queryKeys.customer.appointments(queryScope),
  });
  const queues = useQuery({
    ...queueForegroundFreshness,
    queryFn: ({ signal }) => queueApi.getMine(signal),
    queryKey: queryKeys.customer.queues(queryScope),
  });
  const cancel = useMutation({
    mutationFn: ({ appointmentId, reason }: { appointmentId: string; reason: string }) =>
      customerApi.cancelAppointment(appointmentId, reason),
    onError: async (error) => {
      const refreshed = await refreshAppointmentQueryAfterConflict({
        error,
        queryClient,
        queryKey: queryKeys.customer.appointments(queryScope),
      });
      if (refreshed) {
        setConfirmingId(null);
        setCancellationReason('');
      }
    },
    onSuccess: async () => {
      setConfirmingId(null);
      setCancellationReason('');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.customer.appointments(queryScope),
      });
    },
  });
  const cancelQueue = useMutation({
    mutationFn: queueApi.cancel,
    onError: (error) => refreshQueueQueriesAfterConflict({
      error,
      queryClient,
      queryKeys: [queryKeys.customer.queues(queryScope)],
    }),
    onSuccess: async (_, queueEntryId) => {
      const entry = queues.data?.find((item) => item.id === queueEntryId);
      await Promise.all([
        queryClient.invalidateQueries({
          exact: true,
          queryKey: queryKeys.customer.queues(queryScope),
        }),
        ...(entry ? [queryClient.invalidateQueries({
          exact: true,
          queryKey: queryKeys.public.queueAvailability(entry.businessId, entry.employeeServiceId),
        })] : []),
      ]);
    },
  });

  const upcoming =
    appointments.data?.filter((appointment) =>
      isActiveAppointmentStatus(appointment.status),
    ) ?? [];
  const history =
    appointments.data?.filter((appointment) => !upcoming.includes(appointment)) ?? [];
  const cancelError = cancel.error instanceof ApiError ? cancel.error.message : null;
  const queueError =
    queues.error instanceof ApiError
      ? queues.error.message
      : cancelQueue.error instanceof ApiError
        ? cancelQueue.error.message
        : null;
  const activeQueues =
    queues.data?.filter((entry) =>
      isActiveQueueStatus(entry.status),
    ) ?? [];
  const queueHistory =
    queues.data?.filter((entry) => !activeQueues.includes(entry)) ?? [];

  const renderCard = (appointment: CustomerAppointment) => (
    <AppointmentCard
      appointment={appointment}
      canceling={
        cancel.isPending && cancel.variables?.appointmentId === appointment.appointmentId
      }
      confirming={confirmingId === appointment.appointmentId}
      key={appointment.appointmentId}
      onCancel={() => {
        setCancellationReason('');
        setConfirmingId((current) =>
          current === appointment.appointmentId ? null : appointment.appointmentId,
        );
      }}
      onConfirm={() =>
        cancel.mutate({
          appointmentId: appointment.appointmentId,
          reason: cancellationReason.trim(),
        })
      }
      onReasonChange={setCancellationReason}
      onReview={() =>
        router.push({
          pathname: '/customer/appointments/[appointmentId]/review',
          params: { appointmentId: appointment.appointmentId },
        })
      }
      reason={cancellationReason}
    />
  );

  return (
    <AppScreen>
      <AppTopBar eyebrow="Müşteri" title="Randevularım" />
      <View style={styles.hero}>
        <SectionHeading
          description="Yaklaşan randevularını yönet, geçmiş hizmetlerini değerlendir."
          title="Programın burada"
        />
      </View>
      <View style={styles.section}>
        <SectionHeading
          description="Canlı sıra numaranı ve tahmini bekleme süreni buradan takip et."
          title="Sıralarım"
        />
        {queues.isPending ? <LoadingState label="Sıralar yükleniyor…" /> : null}
        {queueError ? <AppText style={{ color: theme.danger }}>{queueError}</AppText> : null}
        {activeQueues.map((entry) => (
          <QueueCard
            canceling={cancelQueue.isPending && cancelQueue.variables === entry.id}
            entry={entry}
            key={entry.id}
            onCancel={() => cancelQueue.mutate(entry.id)}
          />
        ))}
        {queues.data?.length === 0 ? (
          <AppText muted>Şu anda kayıtlı olduğun bir canlı sıra yok.</AppText>
        ) : null}
        {queueHistory.length ? (
          <View style={styles.queueHistory}>
            <AppText muted variant="caption">Geçmiş sıralar</AppText>
            {queueHistory.map((entry) => (
              <QueueCard
                canceling={false}
                entry={entry}
                key={entry.id}
                onCancel={() => undefined}
              />
            ))}
          </View>
        ) : null}
      </View>
      {appointments.isPending ? <LoadingState label="Randevular yükleniyor…" /> : null}
      {appointments.isError ? (
        <ErrorState
          message={
            appointments.error instanceof ApiError ? appointments.error.message : undefined
          }
          onRetry={() => void appointments.refetch()}
        />
      ) : null}
      {cancelError ? (
        <AppText style={{ color: theme.danger }} variant="caption">
          {cancelError}
        </AppText>
      ) : null}
      {appointments.data?.length === 0 ? (
        <EmptyState
          actionLabel="İşletme keşfet"
          description="İlk randevunu oluşturduğunda burada göreceksin."
          onAction={() => router.push('/customer')}
          title="Henüz randevun yok"
        />
      ) : null}
      {upcoming.length ? (
        <View style={styles.section}>
          <SectionHeading title="Yaklaşan" />
          {upcoming.map(renderCard)}
        </View>
      ) : null}
      {history.length ? (
        <View style={styles.section}>
          <SectionHeading title="Geçmiş" />
          {history.map(renderCard)}
        </View>
      ) : null}
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.md },
  cardHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  details: { gap: spacing.xxs },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 220 },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  queueHistory: { gap: spacing.md },
  queueNumberRow: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.lg,
  },
  section: { gap: spacing.md, paddingBottom: spacing.xl },
});
