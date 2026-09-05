import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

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
import { ApiError } from '@/services/api/api-client';
import { AppointmentStatus } from '@/services/api/contracts';
import { employeeApi } from '@/services/api/employee-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatTime, getLocalDateKey } from '@/utils/formatters';

const initialDate = getLocalDateKey();
const appointmentStatuses = {
  [AppointmentStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [AppointmentStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [AppointmentStatus.Completed]: { label: 'Tamamlandı', tone: 'info' },
  [AppointmentStatus.Canceled]: { label: 'İptal', tone: 'danger' },
  [AppointmentStatus.NoShow]: { label: 'Gelmedi', tone: 'neutral' },
} as const;

export function EmployeeTodayScreen() {
  const queryScope = useSessionQueryScope();
  const [date, setDate] = useState(initialDate);
  const profile = useQuery({
    queryFn: ({ signal }) => employeeApi.getProfile(signal),
    queryKey: queryKeys.employee.profile(queryScope),
  });
  const appointments = useQuery({
    enabled: /^\d{4}-\d{2}-\d{2}$/.test(date),
    queryFn: ({ signal }) => employeeApi.getAppointments(date, signal),
    queryKey: queryKeys.employee.appointments.byDate(queryScope, date),
  });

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
          <AppTextField
            helperText="YYYY-AA-GG"
            label="Program tarihi"
            onChangeText={setDate}
            placeholder="2030-01-02"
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
      <View style={styles.list}>
        {appointments.data?.map((appointment) => {
          const status = appointmentStatuses[appointment.status];
          return (
            <AppCard key={appointment.id} style={styles.appointment}>
              <View style={styles.timeColumn}>
                <AppText variant="heading">{formatTime(appointment.startAtUtc)}</AppText>
                <AppText muted variant="caption">
                  Bitiş {formatTime(appointment.endAtUtc)}
                </AppText>
              </View>
              <View style={styles.grow}>
                <AppText variant="bodyStrong">{appointment.customerName}</AppText>
                <AppText muted>{appointment.serviceName}</AppText>
                <AppText muted variant="caption">
                  {formatCurrency(appointment.totalPrice)}
                </AppText>
                {appointment.customerNote ? (
                  <AppText variant="caption">Not: {appointment.customerNote}</AppText>
                ) : null}
              </View>
              <StatusPill label={status.label} tone={status.tone} />
            </AppCard>
          );
        })}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  appointment: {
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
