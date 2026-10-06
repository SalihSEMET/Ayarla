import { useQuery } from '@tanstack/react-query';
import { StyleSheet, View } from 'react-native';
import QRCode from 'react-native-qrcode-svg';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { useBusinessTimeZone } from '@/hooks/use-business-date';
import { ApiError } from '@/services/api/api-client';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useAttendanceQrRealtime } from '@/services/realtime/use-attendance-qr-realtime';
import { formatDateTime } from '@/utils/formatters';

export function OwnerAttendanceQrScreen() {
  const queryScope = useSessionQueryScope();
  const timeZoneId = useBusinessTimeZone();
  const realtime = useAttendanceQrRealtime();
  const qr = useQuery({
    queryFn: ({ signal }) => ownerApi.getAttendanceQr(signal),
    queryKey: queryKeys.owner.attendanceQr(queryScope),
    refetchInterval: 30_000,
    refetchIntervalInBackground: true,
  });

  return (
    <AppScreen contentStyle={styles.content}>
      <AppTopBar eyebrow="İşletme yöneticisi" title="Mesai ekranı" />
      <View style={styles.hero}>
        <SectionHeading
          description="Bu ekranı işletmedeki tablet veya bilgisayarda açık tut. Kod güvenli olarak düzenli yenilenir."
          title="Dinamik mesai QR"
        />
        <StatusPill
          label={realtime.status.label}
          tone={realtime.status.tone}
        />
        {realtime.phase === 'failed' ? (
          <AppCard style={styles.realtimeRecovery}>
            <View style={styles.realtimeRecoveryCopy}>
              <AppText variant="bodyStrong">Canlı QR yenilemesi durdu</AppText>
              <AppText muted variant="caption">
                Kod 30 saniyelik REST yedeğiyle güncel kalır. Bağlantıyı şimdi yeniden
                deneyebilirsin.
              </AppText>
            </View>
            <AppButton
              label="Canlı bağlantıyı yeniden dene"
              onPress={realtime.retryNow}
              variant="secondary"
            />
          </AppCard>
        ) : null}
      </View>
      {qr.isPending ? <LoadingState label="Güvenli kod hazırlanıyor…" /> : null}
      {qr.isError ? (
        <ErrorState
          message={qr.error instanceof ApiError ? qr.error.message : undefined}
          onRetry={() => void qr.refetch()}
        />
      ) : null}
      {qr.data ? (
        <AppCard style={styles.qrCard}>
          <View style={styles.qrSurface}>
            <QRCode
              backgroundColor="#FFFFFF"
              color="#08261F"
              quietZone={12}
              size={240}
              value={qr.data.token}
            />
          </View>
          <AppText variant="heading">Çalışan uygulamasından okut</AppText>
          <AppText muted style={styles.centered} variant="caption">
            Geçerlilik sonu: {formatDateTime(qr.data.expiresAtUtc, timeZoneId)} · Yaklaşık{' '}
            {qr.data.refreshAfterSeconds} saniyede yenilenir.
          </AppText>
          <AppButton
            label="Şimdi yenile"
            loading={qr.isFetching}
            onPress={() => void qr.refetch()}
            variant="secondary"
          />
        </AppCard>
      ) : null}
      <AppText muted style={styles.securityNote} variant="caption">
        QR içeriği işletmeye, tek kullanımlık token kimliğine ve sunucu zamanına bağlıdır.
        Ekran görüntüsü süresi dolduğunda kullanılamaz.
      </AppText>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  centered: { maxWidth: 520, textAlign: 'center' },
  content: { maxWidth: 760 },
  hero: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  qrCard: { alignItems: 'center', gap: spacing.lg, paddingVertical: spacing.xl },
  qrSurface: { backgroundColor: '#FFFFFF', padding: spacing.sm },
  realtimeRecovery: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  realtimeRecoveryCopy: { flex: 1, gap: spacing.xs, minWidth: 240 },
  securityNote: { paddingVertical: spacing.lg, textAlign: 'center' },
});
