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
} from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

const statusDetails = {
  [AppointmentStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [AppointmentStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [AppointmentStatus.Completed]: { label: 'Tamamlandı', tone: 'info' },
  [AppointmentStatus.Canceled]: { label: 'İptal edildi', tone: 'danger' },
  [AppointmentStatus.NoShow]: { label: 'Katılım olmadı', tone: 'neutral' },
} as const;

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
  const theme = useAppTheme();
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const appointments = useQuery({
    queryFn: customerApi.getAppointments,
    queryKey: ['customer', 'appointments'],
  });
  const cancel = useMutation({
    mutationFn: customerApi.cancelAppointment,
    onSuccess: async () => {
      setConfirmingId(null);
      await queryClient.invalidateQueries({ queryKey: ['customer', 'appointments'] });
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
  section: { gap: spacing.md, paddingBottom: spacing.xl },
});
