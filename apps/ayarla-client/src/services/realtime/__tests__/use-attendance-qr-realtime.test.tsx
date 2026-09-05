import type { HubConnection } from '@microsoft/signalr';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook } from '@testing-library/react-native';
import type { PropsWithChildren } from 'react';

import type { AttendanceQrCode } from '@/services/api/contracts';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';

import { useAttendanceQrRealtime } from '../use-attendance-qr-realtime';
import {
  useRealtimeConnection,
  type UseRealtimeConnectionOptions,
} from '../use-realtime-connection';

jest.mock('../../query/use-session-query-scope', () => ({
  isCurrentSessionQueryScope: jest.fn(() => true),
  useOptionalSessionQueryScope: jest.fn(),
}));
jest.mock('../use-realtime-connection', () => ({
  useRealtimeConnection: jest.fn(),
}));

const scope: SessionQueryScope = {
  mode: 'owner',
  sessionEpoch: 8,
  tenantId: 'tenant-a',
  userId: 'owner-a',
};

type Handler = (payload: AttendanceQrCode) => void;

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

describe('useAttendanceQrRealtime', () => {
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

  it('reconciles the QR cache after reconnect and accepts pushed rotations', async () => {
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
    const wrapper = ({ children }: PropsWithChildren) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    const { unmount } = await renderHook(useAttendanceQrRealtime, { wrapper });
    const options = jest.mocked(useRealtimeConnection).mock.calls[0]?.[0] as
      | UseRealtimeConnectionOptions
      | undefined;

    expect(options).toMatchObject({
      connectionName: 'attendance-qr',
      enabled: true,
      path: '/hubs/attendance-qr',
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
      queryKey: queryKeys.owner.attendanceQr(scope),
    });
    await act(async () => {
      resolveInvalidation();
      await recovery;
    });
    expect(recoveryComplete).toBe(true);

    const qr: AttendanceQrCode = {
      expiresAtUtc: '2026-09-06T12:01:00Z',
      refreshAfterSeconds: 30,
      token: 'rotated-qr-token',
    };
    await act(() => handlers.get('QrCodeRefreshed')?.(qr));
    expect(queryClient.getQueryData(queryKeys.owner.attendanceQr(scope))).toEqual(qr);

    isCurrentSessionQueryScope.mockReturnValue(false);
    await act(() =>
      handlers.get('QrCodeRefreshed')?.({ ...qr, token: 'stale-token' }),
    );
    expect(queryClient.getQueryData(queryKeys.owner.attendanceQr(scope))).toEqual(qr);

    removeHandler?.();
    expect(connection.off).toHaveBeenCalledWith(
      'QrCodeRefreshed',
      expect.any(Function),
    );
    await unmount();
    queryClient.clear();
  });
});
