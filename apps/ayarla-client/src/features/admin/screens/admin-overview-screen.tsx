import { useQuery } from '@tanstack/react-query';
import { StyleSheet, View } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { adminApi } from '@/services/api/admin-api';
import { ApiError } from '@/services/api/api-client';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency } from '@/utils/formatters';

import { MetricCard } from '../../owner/components/metric-card';

export function AdminOverviewScreen() {
  const queryScope = useSessionQueryScope();
  const summary = useQuery({
    queryFn: ({ signal }) => adminApi.getSummary(signal),
    queryKey: queryKeys.admin.summary(queryScope),
    refetchInterval: 60_000,
  });

  return (
    <AppScreen>
      <AppTopBar eyebrow="Super Admin" title="Platform operasyonu" />
      <View style={styles.hero}>
        <SectionHeading
          description="Ayarla genelindeki gerçek işletme, kullanıcı ve randevu hacmini izle."
          title="Platform özeti"
        />
      </View>
      {summary.isPending ? <LoadingState label="Platform özeti hazırlanıyor…" /> : null}
      {summary.isError ? (
        <ErrorState
          message={summary.error instanceof ApiError ? summary.error.message : undefined}
          onRetry={() => void summary.refetch()}
        />
      ) : null}
      {summary.data ? (
        <>
          <View style={styles.metrics}>
            <MetricCard label="Aktif işletme" value={String(summary.data.activeBusinesses)} />
            <MetricCard label="Aktif kullanıcı" value={String(summary.data.activeUsers)} />
            <MetricCard label="Toplam randevu" value={String(summary.data.totalAppointments)} />
            <MetricCard
              label="Tamamlanan hacim"
              value={formatCurrency(summary.data.completedTransactionVolume)}
            />
          </View>
          <View style={styles.section}>
            <SectionHeading title="Operasyon sinyalleri" />
            <View style={styles.signalGrid}>
              <AppCard style={styles.signalCard}>
                <AppText variant="title">{summary.data.pendingAppointments}</AppText>
                <AppText muted>Onay bekleyen randevu</AppText>
              </AppCard>
              <AppCard style={styles.signalCard}>
                <AppText variant="title">{summary.data.completedAppointments}</AppText>
                <AppText muted>Tamamlanan randevu</AppText>
              </AppCard>
              <AppCard style={styles.signalCard}>
                <AppText variant="title">{summary.data.failedReminders}</AppText>
                <AppText muted>Başarısız hatırlatma</AppText>
              </AppCard>
            </View>
          </View>
          <AppCard style={styles.note}>
            <AppText variant="bodyStrong">Finansal kapsam notu</AppText>
            <AppText muted>
              Gösterilen tutar tamamlanmış randevuların hizmet hacmidir. Ödeme ve komisyon
              altyapısı henüz bulunmadığı için tahmini gelir veya komisyon üretilmez.
            </AppText>
          </AppCard>
        </>
      ) : null}
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  note: { gap: spacing.sm, marginBottom: spacing.xl },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  signalCard: { flex: 1, gap: spacing.xs, minWidth: 210 },
  signalGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
});
