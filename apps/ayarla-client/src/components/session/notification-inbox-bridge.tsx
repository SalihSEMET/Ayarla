import type { HubConnection } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';

import type { InboxNotification } from '@/services/api/notification-inbox-api';
import { presentInboxNotification } from '@/services/notifications/device-notifications';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useRealtimeConnection } from '@/services/realtime/use-realtime-connection';

export function NotificationInboxBridge() {
  const scope = useOptionalSessionQueryScope();
  const queryClient = useQueryClient();
  const reconcile = useCallback(async () => {
    if (!scope || !isCurrentSessionQueryScope(scope)) return;
    await queryClient.invalidateQueries({ queryKey: queryKeys.inbox.all(scope) });
    await queryClient.invalidateQueries({ queryKey: queryKeys.marketplace.all(scope) });
  }, [queryClient, scope]);
  const configureConnection = useCallback((connection: HubConnection) => {
    const receive = (notification: InboxNotification) => {
      if (!scope || notification.recipientUserId !== scope.userId || !isCurrentSessionQueryScope(scope)) return;
      void reconcile();
      void queryClient.invalidateQueries({ queryKey: queryKeys.chat.all(scope) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.queue.all(scope) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.operations.all(scope) });
      if (scope.mode === 'customer') void queryClient.invalidateQueries({ queryKey: queryKeys.customer.appointments(scope) });
      if (scope.mode === 'owner') void queryClient.invalidateQueries({ queryKey: queryKeys.owner.all(scope) });
      if (scope.mode === 'employee') void queryClient.invalidateQueries({ queryKey: queryKeys.employee.appointments.all(scope) });
      void presentInboxNotification(notification).catch(() => undefined);
    };
    connection.on('NotificationReceived', receive);
    return () => connection.off('NotificationReceived', receive);
  }, [queryClient, reconcile, scope]);
  useRealtimeConnection({ configureConnection, connectionKey: scope ? `inbox:${scope.sessionEpoch}` : 'inbox:disabled',
    connectionName: 'inbox', enabled: Boolean(scope), onConnected: reconcile, path: '/hubs/inbox' });
  return null;
}
