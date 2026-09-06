import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { QueuePolicyEditor } from '@/features/queue/components/queue-policy-editor';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { ServiceApprovalStatus } from '@/services/api/contracts';
import { employeeApi } from '@/services/api/employee-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency } from '@/utils/formatters';

const serviceStatuses = {
  [ServiceApprovalStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [ServiceApprovalStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [ServiceApprovalStatus.Rejected]: { label: 'Reddedildi', tone: 'danger' },
} as const;

export function EmployeeServicesScreen() {
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [serviceName, setServiceName] = useState('');
  const [duration, setDuration] = useState('30');
  const [buffer, setBuffer] = useState('0');
  const services = useQuery({
    queryFn: ({ signal }) => employeeApi.getServices(signal),
    queryKey: queryKeys.employee.services(queryScope),
  });
  const proposal = useMutation({
    mutationFn: () =>
      employeeApi.proposeService({
        proposedBufferInMinutes: Number(buffer),
        proposedDurationInMinutes: Number(duration),
        serviceName: serviceName.trim(),
      }),
    onSuccess: async () => {
      setServiceName('');
      setDuration('30');
      setBuffer('0');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.employee.services(queryScope),
      });
    },
  });
  const valid =
    serviceName.trim().length >= 2 &&
    Number.isInteger(Number(duration)) &&
    Number(duration) >= 5 &&
    Number.isInteger(Number(buffer)) &&
    Number(buffer) >= 0;
  const proposalError =
    proposal.error instanceof ApiError ? proposal.error.message : null;

  return (
    <AppScreen>
      <AppTopBar eyebrow="Çalışan" title="Hizmetlerim" />
      <View style={styles.hero}>
        <SectionHeading
          description="Hizmetin adını, süresini ve randevular arasındaki hazırlık payını yöneticine öner."
          title="Yeni hizmet öner"
        />
      </View>
      <AppCard style={styles.form}>
        <AppTextField
          label="Hizmet adı"
          onChangeText={setServiceName}
          placeholder="Örn. Saç kesimi"
          value={serviceName}
        />
        <View style={styles.formRow}>
          <View style={styles.grow}>
            <AppTextField
              keyboardType="number-pad"
              label="Hizmet süresi (dk)"
              onChangeText={setDuration}
              value={duration}
            />
          </View>
          <View style={styles.grow}>
            <AppTextField
              keyboardType="number-pad"
              label="Hazırlık payı (dk)"
              onChangeText={setBuffer}
              value={buffer}
            />
          </View>
        </View>
        {proposalError ? (
          <AppText style={{ color: theme.danger }} variant="caption">
            {proposalError}
          </AppText>
        ) : null}
        {proposal.isSuccess ? (
          <AppText style={{ color: theme.primary }} variant="caption">
            Önerin yönetici onayına gönderildi.
          </AppText>
        ) : null}
        <AppButton
          disabled={!valid}
          fullWidth
          label="Onaya gönder"
          loading={proposal.isPending}
          onPress={() => proposal.mutate()}
        />
      </AppCard>

      <View style={styles.section}>
        <SectionHeading title="Hizmet durumları" />
        {services.isPending ? <LoadingState label="Hizmetler yükleniyor…" /> : null}
        {services.isError ? (
          <ErrorState
            message={services.error instanceof ApiError ? services.error.message : undefined}
            onRetry={() => void services.refetch()}
          />
        ) : null}
        {services.data?.length === 0 ? (
          <AppText muted>Henüz bir hizmet tanımın yok.</AppText>
        ) : null}
        {services.data?.map((service) => {
          const status = serviceStatuses[service.approvalStatus];
          return (
            <AppCard key={service.id} style={styles.serviceCard}>
              <View style={styles.serviceHeading}>
                <View style={styles.grow}>
                  <AppText variant="bodyStrong">{service.serviceName}</AppText>
                  <AppText muted variant="caption">
                    Öneri: {service.proposedDurationInMinutes} dk +{' '}
                    {service.proposedBufferInMinutes} dk hazırlık
                  </AppText>
                </View>
                <StatusPill label={status.label} tone={status.tone} />
              </View>
              {service.approvalStatus === ServiceApprovalStatus.Approved ? (
                <>
                  <AppText muted variant="caption">
                    Yayında: {service.durationInMinutes} dk ·{' '}
                    {service.price === null ? 'Fiyat bekliyor' : formatCurrency(service.price)}
                  </AppText>
                  <QueuePolicyEditor employeeServiceId={service.id} />
                </>
              ) : null}
              {service.rejectionReason ? (
                <AppText style={{ color: theme.danger }} variant="caption">
                  Yönetici notu: {service.rejectionReason}
                </AppText>
              ) : null}
            </AppCard>
          );
        })}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  form: { gap: spacing.md },
  formRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  serviceCard: { gap: spacing.sm },
  serviceHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
});
