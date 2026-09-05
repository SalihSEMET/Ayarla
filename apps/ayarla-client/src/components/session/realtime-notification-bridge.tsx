import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';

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
import { createHubConnection } from '@/services/realtime/connection-factory';

export function RealtimeNotificationBridge() {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();

  useEffect(() => {
    if (queryScope?.mode !== 'customer') return;
    const reminderKey = queryKeys.customer.reminders(queryScope);
    const connection = createHubConnection('/hubs/notifications');
    const receive = (notification: AppointmentReminderNotification) => {
      if (!isCurrentSessionQueryScope(queryScope)) return;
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
        reminderKey,
        (current = []) => [
          reminder,
          ...current.filter((item) => item.reminderId !== reminder.reminderId),
        ],
      );
      void presentAppointmentReminder(notification);
    };
    connection.on('AppointmentReminderReceived', receive);
    void connection.start().catch(() => {
      // REST reminder history remains the durable reconnect fallback.
    });

    return () => {
      connection.off('AppointmentReminderReceived', receive);
      void connection.stop();
    };
  }, [queryClient, queryScope]);

  return null;
}
