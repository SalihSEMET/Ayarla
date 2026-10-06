import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { type Href, useRouter } from 'expo-router';
import { StyleSheet, Switch, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { type InboxNotification, notificationInboxApi, type NotificationPreference } from '@/services/api/notification-inbox-api';
import { getDeviceNotificationPermission, requestDeviceNotificationPermission } from '@/services/notifications/device-notifications';
import { getSafeNotificationUrl } from '@/services/notifications/notification-presentation';
import { syncCurrentPushDevice } from '@/services/notifications/push-registration';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { getSessionHome } from '@/services/session/session-routing';
import { formatDateTime } from '@/utils/formatters';

const categories = { appointments: 'Randevular', queue: 'Sıra çağrıları', chat: 'Mesajlar' };

export function NotificationInboxScreen() {
  const scope = useSessionQueryScope();
  const queryClient = useQueryClient();
  const router = useRouter();
  const refresh = async () => {
    if (isCurrentSessionQueryScope(scope)) await queryClient.invalidateQueries({ queryKey: queryKeys.inbox.all(scope) });
  };
  const inbox = useInfiniteQuery({ queryKey: queryKeys.inbox.list(scope), initialPageParam: null as string | null,
    queryFn: ({ pageParam, signal }) => notificationInboxApi.list(pageParam, signal),
    getNextPageParam: (page) => page.nextCursor ?? undefined });
  const preferences = useQuery({ queryKey: queryKeys.inbox.preferences(scope), queryFn: ({ signal }) => notificationInboxApi.preferences(signal) });
  const permission = useQuery({ queryKey: queryKeys.device.notificationPermission, queryFn: getDeviceNotificationPermission });
  const read = useMutation({ mutationFn: (id: string | undefined) => notificationInboxApi.read(id), onSuccess: refresh });
  const preference = useMutation({ mutationFn: (item: NotificationPreference) => notificationInboxApi.updatePreference(item), onSuccess: refresh });
  const allow = useMutation({ mutationFn: async () => {
    const result = await requestDeviceNotificationPermission();
    if (result === 'granted' && isCurrentSessionQueryScope(scope)) await syncCurrentPushDevice();
    return result;
  }, onSuccess: (result) => queryClient.setQueryData(queryKeys.device.notificationPermission, result) });
  const open = async (notification: InboxNotification) => {
    await read.mutateAsync(notification.id);
    if (!isCurrentSessionQueryScope(scope)) return;
    const url = getSafeNotificationUrl(notification.targetUrl);
    // A notification does not silently change the user's selected role/tenant.
    router.push((url && (url === '/notifications' || url === `/${scope.mode}` || url.startsWith(`/${scope.mode}/`))
      ? url : getSessionHome(scope.mode)) as Href);
  };
  const items = [...new Map(inbox.data?.pages.flatMap(page => page.items).map(item => [item.id, item]) ?? []).values()];
  return <AppScreen>
    <AppTopBar title="Bildirimler" actions={<AppButton label="Geri" variant="ghost" onPress={() => router.replace(getSessionHome(scope.mode))} />} />
    <View style={styles.actions}>
      <AppButton label="Yenile" variant="secondary" onPress={() => void refresh()} />
      <AppButton label="Tümünü okundu işaretle" variant="ghost" loading={read.isPending} onPress={() => read.mutate(undefined)} />
    </View>
    <AppCard style={styles.card}>
      <AppText variant="bodyStrong">Cihaz bildirim tercihleri</AppText>
      <AppText muted variant="caption">Bu seçimler push bildirimlerini yönetir. Bildirim kutusundaki kayıtlar korunur.</AppText>
      {preferences.isPending ? <LoadingState label="Tercihler yükleniyor…" /> : null}
      {preferences.isError ? <ErrorState onRetry={() => void preferences.refetch()} /> : null}
      {preferences.data?.map(item => <View key={item.category} style={styles.preference}>
        <AppText>{categories[item.category]}</AppText>
        <Switch accessibilityLabel={`${categories[item.category]} cihaz bildirimleri`} disabled={preference.isPending}
          value={item.pushEnabled} onValueChange={pushEnabled => preference.mutate({ ...item, pushEnabled })} />
      </View>)}
      <AppText muted variant="caption">{permission.data === 'unsupported' ? 'Web sürümünde bildirim kutusu kullanılır; push mobil cihaz içindir.' :
        permission.data === 'granted' ? 'Bu cihazda bildirim izni açık.' : 'Cihaz bildirimleri için izin gerekli.'}</AppText>
      {permission.data === 'denied' ? <AppButton label="Cihaz bildirimlerine izin ver" variant="secondary" loading={allow.isPending} onPress={() => allow.mutate()} /> : null}
    </AppCard>
    {read.isError || preference.isError || allow.isError ? <ErrorState message="Bildirim ayarı kaydedilemedi. Yeniden deneyebilirsin." /> : null}
    {inbox.isPending ? <LoadingState label="Bildirimler yükleniyor…" /> : null}
    {inbox.isError ? <ErrorState onRetry={() => void inbox.refetch()} /> : null}
    {!inbox.isPending && !inbox.isError && items.length === 0 ? <EmptyState title="Henüz bildirim yok" description="Yeni randevu, sıra ve mesaj bildirimlerin burada görünecek." /> : null}
    <View style={styles.list}>{items.map(item => <AppCard key={item.id} style={styles.card}>
      <View style={styles.preference}><AppText variant="bodyStrong">{item.title}</AppText>
        <StatusPill label={item.readAtUtc ? 'Okundu' : 'Yeni'} tone={item.readAtUtc ? 'neutral' : 'info'} /></View>
      <AppText>{item.body}</AppText><AppText muted variant="caption">{formatDateTime(item.occurredAtUtc, item.timeZoneId)}</AppText>
      <View style={styles.actions}>
        <AppButton label="Aç" variant="secondary" disabled={read.isPending} onPress={() => void open(item).catch(() => undefined)} />
        {!item.readAtUtc ? <AppButton label="Okundu işaretle" variant="ghost" loading={read.isPending} onPress={() => read.mutate(item.id)} /> : null}
      </View>
    </AppCard>)}</View>
    {inbox.hasNextPage ? <AppButton label="Daha eski bildirimler" variant="ghost" loading={inbox.isFetchingNextPage} onPress={() => void inbox.fetchNextPage()} /> : null}
  </AppScreen>;
}

const styles = StyleSheet.create({ actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm, paddingVertical: spacing.md },
  card: { gap: spacing.sm }, list: { gap: spacing.md, paddingVertical: spacing.md },
  preference: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: spacing.sm } });
