import type { HubConnection } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';

import type {
  AppointmentReminder,
  AppointmentReminderNotification,
} from '@/services/api/contracts';
import { ReminderDeliveryStatus } from '@/services/api/contracts';
import { presentAppointmentReminder } from '@/services/notifications/device-notifications';
import { queryKeys } from '@/services/query/query-keys';
import {
  isCurrentSessionQueryScope,
  useOptionalSessionQueryScope,
} from '@/services/query/use-session-query-scope';
import { useRealtimeConnection } from '@/services/realtime/use-realtime-connection';

export function RealtimeNotificationBridge() {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();

  const configureConnection = useCallback(
    (connection: HubConnection) => {
      const receive = (notification: AppointmentReminderNotification) => {
        if (
          queryScope?.mode !== 'customer' ||
          !isCurrentSessionQueryScope(queryScope)
        ) {
          return;
        }

        const reminder: AppointmentReminder = {
          appointmentId: notification.appointmentId,
          appointmentStartAtUtc: notification.appointmentStartAtUtc,
          businessId: notification.businessId,
          businessName: notification.businessName,
          deliveredAtUtc: new Date().toISOString(),
          reminderId: notification.reminderId,
          status: ReminderDeliveryStatus.Delivered,
          type: notification.type,
        };
        queryClient.setQueryData<AppointmentReminder[]>(
          queryKeys.customer.reminders(queryScope),
          (current = []) => [
            reminder,
            ...current.filter((item) => item.reminderId !== reminder.reminderId),
          ],
        );
        void presentAppointmentReminder(notification).catch(() => undefined);
      };

      connection.on('AppointmentReminderReceived', receive);
      return () => connection.off('AppointmentReminderReceived', receive);
    },
    [queryClient, queryScope],
  );

  const refreshReminderHistory = useCallback(async () => {
    if (
      queryScope?.mode !== 'customer' ||
      !isCurrentSessionQueryScope(queryScope)
    ) {
      throw new Error('The reminder session scope is no longer current.');
    }

    // Reminder history is durable and reconciles any notifications missed
    // while the realtime channel was paused or reconnecting.
    await Promise.allSettled([
      queryClient.invalidateQueries({
        queryKey: queryKeys.customer.reminders(queryScope),
      }),
    ]);
  }, [queryClient, queryScope]);

  useRealtimeConnection({
    configureConnection,
    connectionKey: queryScope
      ? `notifications:${queryScope.sessionEpoch}`
      : 'notifications:disabled',
    connectionName: 'notifications',
    enabled: queryScope?.mode === 'customer',
    onConnected: refreshReminderHistory,
    path: '/hubs/notifications',
  });

  return null;
}
