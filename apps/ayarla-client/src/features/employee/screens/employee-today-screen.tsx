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
import { useBusinessDate } from '@/hooks/use-business-date';
import { ApiError } from '@/services/api/api-client';
import type {
  AppointmentLifecycleAction,
  TenantAppointment,
} from '@/services/api/contracts';
import { employeeApi } from '@/services/api/employee-api';
import {
  appointmentForegroundFreshness,
  refreshAppointmentQueryAfterConflict,
} from '@/services/query/appointment-query-freshness';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import {
  formatCurrency,
  formatDateTime,
  formatTime,
} from '@/utils/formatters';
import { isValidDateKey } from '@/utils/input-values';

export function EmployeeTodayScreen() {
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const [date, setDate, timeZoneId] = useBusinessDate();
  const [pendingTransition, setPendingTransition] = useState<{
    action: AppointmentLifecycleAction;
    appointment: TenantAppointment;
  } | null>(null);
  const [transitionReason, setTransitionReason] = useState('');
  const profile = useQuery({
    queryFn: ({ signal }) => employeeApi.getProfile(signal),
    queryKey: queryKeys.employee.profile(queryScope),
  });
  const appointments = useQuery({
    ...appointmentForegroundFreshness,
    enabled: isValidDateKey(date),
    queryFn: ({ signal }) => employeeApi.getAppointments(date, signal),
    queryKey: queryKeys.employee.appointments.byDate(queryScope, date),
  });
  const transitionAppointment = useMutation({
    mutationFn: ({
      action,
      appointment,
      reason,
    }: NonNullable<typeof pendingTransition> & { reason?: string }) =>
      employeeApi.transitionAppointment(appointment.id, action, reason),
    onError: async (error) => {
      const refreshed = await refreshAppointmentQueryAfterConflict({
        error,
        queryClient,
        queryKey: queryKeys.employee.appointments.byDate(queryScope, date),
      });
      if (refreshed) {
        setPendingTransition(null);
        setTransitionReason('');
      }
    },
    onSuccess: async () => {
      setPendingTransition(null);
      setTransitionReason('');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.employee.appointments.all(queryScope),
      });
    },
  });
  const transitionError =
    transitionAppointment.error instanceof ApiError
      ? transitionAppointment.error.message
      : null;

  return (
    <AppScreen>
      <AppTopBar eyebrow="Çalışan" title="Günlük program" />
      <View style={styles.hero}>
        <SectionHeading
          description={
            profile.data
              ? `${profile.data.firstName} ${profile.data.lastName} · ${profile.data.title}`
              : 'Randevuların işletmenin yerel saatine göre listelenir.'
          }
          title="Bugünün akışı"
        />
        <View style={styles.dateField}>
          <AppDateTimeField
            label="Program tarihi"
            helperText={`${timeZoneId} · işletme yerel tarihi`}
            onChangeText={setDate}
            value={date}
          />
        </View>
      </View>
      <QueueOperationsPanel date={date} />
      {appointments.isPending ? <LoadingState label="Program yükleniyor…" /> : null}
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
          description="Bu tarih için sana atanmış aktif veya geçmiş randevu bulunmuyor."
          title="Programın boş"
        />
      ) : null}
      {transitionError ? <ErrorState message={transitionError} /> : null}
      <View style={styles.list}>
        {appointments.data?.map((appointment) => {
          const status = getAppointmentStatusPresentation(appointment.status);
          const actions = appointment.allowedActions ?? [];
          const isConfirming = pendingTransition?.appointment.id === appointment.id;
          return (
            <AppCard key={appointment.id} style={styles.appointment}>
              <View style={styles.appointmentHeading}>
                <View style={styles.timeColumn}>
                  <AppText variant="heading">{formatTime(appointment.startAtUtc, appointment.timeZoneId)}</AppText>
                  <AppText muted variant="caption">
                    Bitiş {formatTime(appointment.endAtUtc, appointment.timeZoneId)}
                  </AppText>
                </View>
                <View style={styles.grow}>
                  <AppText variant="bodyStrong">{appointment.customerName}</AppText>
                  <AppText muted>{appointment.serviceName}</AppText>
                  <AppText muted variant="caption">
                    {appointment.totalPrice !== null ? formatCurrency(appointment.totalPrice) : 'Fiyat görüntüleme yetkisi yok'}
                  </AppText>
                  {appointment.customerNote ? (
                    <AppText variant="caption">Not: {appointment.customerNote}</AppText>
                  ) : null}
                </View>
                <StatusPill label={status.label} tone={status.tone} />
              </View>
              <AppText muted variant="caption">
                {getAppointmentReasonLabel(appointment.statusReason)} ·{' '}
                {formatDateTime(appointment.statusChangedAtUtc, appointment.timeZoneId)}
              </AppText>
              {appointment.statusReasonNote ? (
                <AppText variant="caption">Neden: {appointment.statusReasonNote}</AppText>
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
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  appointment: {
    gap: spacing.md,
  },
  appointmentHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.lg,
  },
  dateField: { maxWidth: 260 },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 220 },
  hero: { gap: spacing.lg, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  list: { gap: spacing.md },
  timeColumn: { gap: spacing.xxs, minWidth: 110 },
});
