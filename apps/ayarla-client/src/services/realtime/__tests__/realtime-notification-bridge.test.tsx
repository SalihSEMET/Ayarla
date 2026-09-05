import type { HubConnection } from '@microsoft/signalr';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render } from '@testing-library/react-native';

import { RealtimeNotificationBridge } from '@/components/session/realtime-notification-bridge';
import {
  AppointmentReminderType,
  type AppointmentReminderNotification,
} from '@/services/api/contracts';
import { presentAppointmentReminder } from '@/services/notifications/device-notifications';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';

import {
  useRealtimeConnection,
  type UseRealtimeConnectionOptions,
} from '../use-realtime-connection';

jest.mock('../../notifications/device-notifications', () => ({
  presentAppointmentReminder: jest.fn(() => Promise.resolve()),
}));
jest.mock('../../query/use-session-query-scope', () => ({
  isCurrentSessionQueryScope: jest.fn(() => true),
  useOptionalSessionQueryScope: jest.fn(),
}));
jest.mock('../use-realtime-connection', () => ({
  useRealtimeConnection: jest.fn(),
}));

const scope: SessionQueryScope = {
  mode: 'customer',
  sessionEpoch: 12,
  tenantId: null,
  userId: 'customer-a',
};

type Handler = (notification: AppointmentReminderNotification) => void;

function createConnection() {
  const handlers = new Map<string, Handler>();
  const connection = {
    off: jest.fn((eventName: string) => handlers.delete(eventName)),
    on: jest.fn((eventName: string, handler: Handler) => {
      handlers.set(eventName, handler);
    }),
  } as unknown as HubConnection;
  return { connection, handlers };
}

describe('RealtimeNotificationBridge', () => {
  const isCurrentSessionQueryScope = jest.requireMock(
    '../../query/use-session-query-scope',
  ).isCurrentSessionQueryScope as jest.Mock;
  const useOptionalSessionQueryScope = jest.requireMock(
    '../../query/use-session-query-scope',
  ).useOptionalSessionQueryScope as jest.Mock;

  beforeEach(() => {
    jest.clearAllMocks();
    isCurrentSessionQueryScope.mockReturnValue(true);
    useOptionalSessionQueryScope.mockReturnValue(scope);
  });

  it('reconciles durable history after reconnect and stores pushed reminders', async () => {
    const queryClient = new QueryClient();
    const invalidateQueries = jest.spyOn(queryClient, 'invalidateQueries');
    const { connection, handlers } = createConnection();
    jest.mocked(useRealtimeConnection).mockReturnValue({
      connected: true,
      connection,
      retryNow: jest.fn(),
      snapshot: {
        attempt: null,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connected',
      },
    });
    const view = await render(
      <QueryClientProvider client={queryClient}>
        <RealtimeNotificationBridge />
      </QueryClientProvider>,
    );
    const options = jest.mocked(useRealtimeConnection).mock.calls[0]?.[0] as
      | UseRealtimeConnectionOptions
      | undefined;

    expect(options).toMatchObject({
      connectionName: 'notifications',
      enabled: true,
      path: '/hubs/notifications',
    });
    const removeHandler = options?.configureConnection?.(connection);
    let resolveInvalidation: () => void = () => undefined;
    const pendingInvalidation = new Promise<void>((resolve) => {
      resolveInvalidation = resolve;
    });
    invalidateQueries.mockReturnValue(pendingInvalidation);
    let recoveryComplete = false;
    let recovery: Promise<void> | undefined;
    await act(async () => {
      recovery = options?.onConnected?.({
        connection,
        source: 'automatic-reconnect',
      }) as Promise<void> | undefined;
      void recovery?.then(() => {
        recoveryComplete = true;
      });
      await Promise.resolve();
    });
    expect(recoveryComplete).toBe(false);
    expect(invalidateQueries).toHaveBeenCalledWith({
      queryKey: queryKeys.customer.reminders(scope),
    });
    await act(async () => {
      resolveInvalidation();
      await recovery;
    });
    expect(recoveryComplete).toBe(true);

    const notification: AppointmentReminderNotification = {
      appointmentId: 'appointment-a',
      appointmentStartAtUtc: '2026-09-07T12:00:00Z',
      businessId: 'business-a',
      businessName: 'Ayarla Test',
      idempotencyKey: 'reminder-a:delivery-a',
      recipientUserId: 'customer-a',
      reminderId: 'reminder-a',
      type: AppointmentReminderType.TwoHoursBefore,
    };
    await act(() =>
      handlers.get('AppointmentReminderReceived')?.(notification),
    );
    expect(
      queryClient.getQueryData(queryKeys.customer.reminders(scope)),
    ).toEqual([
      expect.objectContaining({
        appointmentId: 'appointment-a',
        reminderId: 'reminder-a',
      }),
    ]);
    expect(presentAppointmentReminder).toHaveBeenCalledWith(notification);

    isCurrentSessionQueryScope.mockReturnValue(false);
    await act(() =>
      handlers.get('AppointmentReminderReceived')?.({
        ...notification,
        reminderId: 'stale-reminder',
      }),
    );
    expect(presentAppointmentReminder).toHaveBeenCalledTimes(1);

    isCurrentSessionQueryScope.mockReturnValue(true);
    jest
      .mocked(presentAppointmentReminder)
      .mockRejectedValueOnce(new Error('native presentation failed'));
    await act(async () => {
      handlers.get('AppointmentReminderReceived')?.({
        ...notification,
        reminderId: 'reminder-b',
      });
      await Promise.resolve();
    });
    expect(presentAppointmentReminder).toHaveBeenCalledTimes(2);

    removeHandler?.();
    expect(connection.off).toHaveBeenCalledWith(
      'AppointmentReminderReceived',
      expect.any(Function),
    );
    await view.unmount();
    queryClient.clear();
  });
});
