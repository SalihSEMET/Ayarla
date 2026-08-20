import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';

import type {
  AppointmentReminder,
  AppointmentReminderNotification,
} from '@/services/api/contracts';
import { ReminderDeliveryStatus } from '@/services/api/contracts';
import { presentAppointmentReminder } from '@/services/notifications/device-notifications';
import { createHubConnection } from '@/services/realtime/connection-factory';
import { useSessionStore } from '@/services/session/session-store';

export function RealtimeNotificationBridge() {
  const queryClient = useQueryClient();
  const customerMode = useSessionStore((state) => state.mode === 'customer');
  const userId = useSessionStore((state) => state.session?.userId);

  useEffect(() => {
    if (!customerMode || !userId) return;
    const connection = createHubConnection('/hubs/notifications');
    const receive = (notification: AppointmentReminderNotification) => {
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
        ['customer', 'reminders'],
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
  }, [customerMode, queryClient, userId]);

  return null;
}
