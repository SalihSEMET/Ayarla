import { useQuery } from '@tanstack/react-query';
import { type Href, useRouter } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { spacing } from '@/constants/theme';
import { notificationInboxApi } from '@/services/api/notification-inbox-api';
import type { SessionQueryScope } from '@/services/query/query-keys';
import { queryKeys } from '@/services/query/query-keys';
import { useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';

export function NotificationInboxBadge() {
  const scope = useOptionalSessionQueryScope();
  return scope ? <ScopedNotificationBadge key={scope.sessionEpoch} scope={scope} /> : null;
}

function ScopedNotificationBadge({ scope }: { scope: SessionQueryScope }) {
  const router = useRouter();
  const unread = useQuery({ queryKey: queryKeys.inbox.unread(scope), queryFn: ({ signal }) => notificationInboxApi.unread(signal),
    refetchInterval: 60_000, staleTime: 15_000 });
  const count = unread.data?.count;
  const label = count ? `Bildirimler (${count > 99 ? '99+' : count})` : 'Bildirimler';
  return <View style={styles.bar}>
    {unread.isError ? <AppText muted variant="caption">Bildirim sayacı alınamadı</AppText> : null}
    <AppButton label={label} onPress={() => router.push('/notifications' as Href)} variant="ghost" />
  </View>;
}
const styles = StyleSheet.create({ bar: { alignItems: 'center', flexDirection: 'row', justifyContent: 'flex-end',
  paddingHorizontal: spacing.md, paddingVertical: spacing.xxs, gap: spacing.sm } });
