import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { type Href, useRouter } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import {
  AppointmentReminderType,
  ReminderDeliveryStatus,
} from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import {
  getDeviceNotificationPermission,
  requestDeviceNotificationPermission,
} from '@/services/notifications/device-notifications';
import { syncCurrentPushDevice } from '@/services/notifications/push-registration';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';

const reminderTypeLabels = {
  [AppointmentReminderType.OneDayBefore]: '1 gün önce',
  [AppointmentReminderType.TwoHoursBefore]: '2 saat önce',
};

const reminderStatuses = {
  [ReminderDeliveryStatus.Pending]: { label: 'Planlandı', tone: 'warning' },
  [ReminderDeliveryStatus.Processing]: { label: 'Gönderiliyor', tone: 'info' },
  [ReminderDeliveryStatus.Delivered]: { label: 'Gönderim kuyruğunda', tone: 'info' },
  [ReminderDeliveryStatus.Failed]: { label: 'Başarısız', tone: 'danger' },
  [ReminderDeliveryStatus.Suppressed]: { label: 'İptal edildi', tone: 'neutral' },
} as const;

export function CustomerAccountScreen() {
  const router = useRouter();
  const theme = useAppTheme();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const error = useSessionStore((state) => state.error);
  const session = useSessionStore((state) => state.session);
  const signOut = useSessionStore((state) => state.signOut);
  const showAccessSelection = useSessionStore((state) => state.showAccessSelection);
  const reminders = useQuery({
    queryFn: ({ signal }) => customerApi.getReminders(signal),
    queryKey: queryKeys.customer.reminders(queryScope),
  });
  const permission = useQuery({
    queryFn: getDeviceNotificationPermission,
    queryKey: queryKeys.device.notificationPermission,
  });
  const requestPermission = useMutation({
    mutationFn: async () => {
      const result = await requestDeviceNotificationPermission();
      if (result === 'granted') await syncCurrentPushDevice();
      return result;
    },
    onSuccess: (result) => {
      queryClient.setQueryData(queryKeys.device.notificationPermission, result);
    },
  });

  const switchAccess = async () => {
    await showAccessSelection();
    router.replace('/select-access');
  };

  const logout = async () => {
    await signOut();
    router.replace('/sign-in');
  };

  return (
    <AppScreen>
      <AppTopBar eyebrow="Müşteri" title="Hesabım" />
      <AppButton label="Favorilerim, aramalarım ve uygunluk bildirimleri" variant="secondary" onPress={() => router.push('/customer/library' as Href)} />
      <View style={styles.hero}>
        <SectionHeading
          description="Oturumunu ve randevu bildirimlerini tek yerden yönet."
          title="Merhaba"
        />
      </View>
      <AppCard style={styles.accountCard}>
        <AppText variant="heading">{session?.email}</AppText>
        <AppButton label="Hesap güvenliği ve cihaz oturumları" variant="secondary" onPress={() => router.push('/account-security' as Href)} />
        <AppButton label="Güven merkezi, davetler ve itirazlar" variant="secondary" onPress={() => router.push('/trust-center' as Href)} />
        <AppText muted variant="caption">
          Müşteri hesabı
        </AppText>
        {session?.tenants.length ? (
          <AppButton
            label="İşletme erişimine geç"
            onPress={() => void switchAccess().catch(() => undefined)}
            variant="secondary"
          />
        ) : null}
        {error ? (
          <AppText
            accessibilityLiveRegion="assertive"
            accessibilityRole="alert"
            style={{ color: theme.danger }}
            variant="caption">
            {error}
          </AppText>
        ) : null}
        <AppButton
          label="Çıkış yap"
          onPress={() => void logout().catch(() => undefined)}
          variant="ghost"
        />
      </AppCard>

      <AppCard style={styles.permissionCard}>
        <View style={styles.grow}>
          <AppText variant="bodyStrong">Cihaz bildirimleri</AppText>
          <AppText muted variant="caption">
            {permission.data === 'granted'
              ? 'Bu cihaz canlı randevu hatırlatmalarını gösterebilir.'
              : permission.data === 'unsupported'
                ? 'Web önizlemede hatırlatmalar uygulama içinde görünür; cihaz bildirimi mobil yapıda test edilir.'
                : 'Mobil cihazda hatırlatma göstermek için izin ver.'}
          </AppText>
        </View>
        {permission.data !== 'granted' && permission.data !== 'unsupported' ? (
          <AppButton
            label="Bildirim izni ver"
            loading={requestPermission.isPending}
            onPress={() => requestPermission.mutate()}
            variant="secondary"
          />
        ) : (
          <StatusPill
            label={permission.data === 'granted' ? 'İzin verildi' : 'Web içi'}
            tone={permission.data === 'granted' ? 'success' : 'neutral'}
          />
        )}
      </AppCard>

      <View style={styles.section}>
        <AppButton label="Tüm bildirimler ve tercihler" variant="secondary" onPress={() => router.push('/notifications' as Href)} />
        <SectionHeading
          description="Randevuların için hazırlanan son bildirim kayıtları."
          title="Bildirimler"
        />
        {reminders.isPending ? <LoadingState label="Bildirimler yükleniyor…" /> : null}
        {reminders.isError ? (
          <ErrorState
            message={reminders.error instanceof ApiError ? reminders.error.message : undefined}
            onRetry={() => void reminders.refetch()}
          />
        ) : null}
        {reminders.data?.length === 0 ? (
          <AppText muted>Henüz planlanmış bir randevu bildirimi yok.</AppText>
        ) : null}
        {reminders.data?.map((reminder) => {
          const status = reminderStatuses[reminder.status];
          return (
            <AppCard key={reminder.reminderId} style={styles.reminderCard}>
              <View style={styles.reminderHeading}>
                <View style={styles.grow}>
                  <AppText variant="bodyStrong">{reminder.businessName}</AppText>
                  <AppText muted variant="caption">
                    Randevu: {formatDateTime(reminder.appointmentStartAtUtc, reminder.timeZoneId)}
                  </AppText>
                </View>
                <StatusPill label={status.label} tone={status.tone} />
              </View>
              <AppText muted variant="caption">
                Hatırlatma: {reminderTypeLabels[reminder.type]}
              </AppText>
            </AppCard>
          );
        })}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  accountCard: { gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  permissionCard: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    marginTop: spacing.md,
  },
  reminderCard: { gap: spacing.sm },
  reminderHeading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
});
