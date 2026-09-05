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
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import {
  AppointmentStatus,
  type CustomerAppointment,
  type QueueEntry,
  QueueEntryStatus,
  QueuePeriod,
} from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { queueApi } from '@/services/api/queue-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

const statusDetails = {
  [AppointmentStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [AppointmentStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [AppointmentStatus.Completed]: { label: 'Tamamlandı', tone: 'info' },
  [AppointmentStatus.Canceled]: { label: 'İptal edildi', tone: 'danger' },
  [AppointmentStatus.NoShow]: { label: 'Katılım olmadı', tone: 'neutral' },
} as const;

const queueStatusDetails = {
  [QueueEntryStatus.Waiting]: { label: 'Sırada bekliyor', tone: 'warning' },
  [QueueEntryStatus.Called]: { label: 'Çağrıldı', tone: 'info' },
  [QueueEntryStatus.Serving]: { label: 'Hizmet başladı', tone: 'success' },
  [QueueEntryStatus.Completed]: { label: 'Tamamlandı', tone: 'neutral' },
  [QueueEntryStatus.Cancelled]: { label: 'İptal edildi', tone: 'danger' },
  [QueueEntryStatus.Expired]: { label: 'Süresi doldu', tone: 'neutral' },
} as const;

const queuePeriodLabels = {
  [QueuePeriod.Daily]: 'Günlük sıra',
  [QueuePeriod.Morning]: 'Sabah sırası',
  [QueuePeriod.Afternoon]: 'Öğleden sonra sırası',
} as const;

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
          <AppText muted variant="caption">
            Önünde {entry.peopleAhead} kişi · yaklaşık {entry.estimatedWaitMinutes} dk
          </AppText>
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
  onReview,
}: {
  appointment: CustomerAppointment;
  canceling: boolean;
  confirming: boolean;
  onCancel: () => void;
  onConfirm: () => void;
  onReview: () => void;
}) {
  const status = statusDetails[appointment.status];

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
        <AppText variant="bodyStrong">{formatDateTime(appointment.startAtUtc)}</AppText>
        <AppText muted>{formatCurrency(appointment.totalPrice)}</AppText>
        {appointment.customerNote ? (
          <AppText muted variant="caption">
            Not: {appointment.customerNote}
          </AppText>
        ) : null}
      </View>
      {confirming ? (
        <View style={styles.confirmation}>
          <AppText variant="bodyStrong">Bu randevuyu iptal etmek istiyor musun?</AppText>
          <View style={styles.actions}>
            <AppButton
              label="Vazgeç"
              onPress={onCancel}
              variant="ghost"
            />
            <AppButton
              label="Evet, iptal et"
              loading={canceling}
              onPress={onConfirm}
              variant="danger"
            />
          </View>
        </View>
      ) : null}
      {!confirming && appointment.canCancel ? (
        <AppButton label="Randevuyu iptal et" onPress={onCancel} variant="ghost" />
      ) : null}
      {appointment.canReview ? (
        <AppButton label="Değerlendir" onPress={onReview} variant="secondary" />
      ) : null}
    </AppCard>
  );
}

export function CustomerAppointmentsScreen() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const appointments = useQuery({
    queryFn: ({ signal }) => customerApi.getAppointments(signal),
    queryKey: queryKeys.customer.appointments(queryScope),
  });
  const queues = useQuery({
    queryFn: ({ signal }) => queueApi.getMine(signal),
    queryKey: queryKeys.customer.queues(queryScope),
    refetchInterval: 10_000,
  });
  const cancel = useMutation({
    mutationFn: customerApi.cancelAppointment,
    onSuccess: async () => {
      setConfirmingId(null);
      await queryClient.invalidateQueries({
        queryKey: queryKeys.customer.appointments(queryScope),
      });
    },
  });
  const cancelQueue = useMutation({
    mutationFn: queueApi.cancel,
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: queryKeys.customer.queues(queryScope),
      });
    },
  });

  const upcoming =
    appointments.data?.filter(
      (appointment) =>
        appointment.status === AppointmentStatus.Pending ||
        appointment.status === AppointmentStatus.Approved,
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
      [
        QueueEntryStatus.Waiting,
        QueueEntryStatus.Called,
        QueueEntryStatus.Serving,
      ].includes(entry.status),
    ) ?? [];
  const queueHistory =
    queues.data?.filter((entry) => !activeQueues.includes(entry)) ?? [];

  const renderCard = (appointment: CustomerAppointment) => (
    <AppointmentCard
      appointment={appointment}
      canceling={cancel.isPending && confirmingId === appointment.appointmentId}
      confirming={confirmingId === appointment.appointmentId}
      key={appointment.appointmentId}
      onCancel={() =>
        setConfirmingId((current) =>
          current === appointment.appointmentId ? null : appointment.appointmentId,
        )
      }
      onConfirm={() => cancel.mutate(appointment.appointmentId)}
      onReview={() =>
        router.push({
          pathname: '/customer/appointments/[appointmentId]/review',
          params: { appointmentId: appointment.appointmentId },
        })
      }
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
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  card: { gap: spacing.md },
  cardHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  confirmation: { gap: spacing.sm },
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
