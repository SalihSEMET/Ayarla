import type { HubConnection } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';

import type { AttendanceQrCode } from '@/services/api/contracts';
import { queryKeys } from '@/services/query/query-keys';
import {
  isCurrentSessionQueryScope,
  useOptionalSessionQueryScope,
} from '@/services/query/use-session-query-scope';

import { getRealtimeStatus } from './realtime-status';
import { useRealtimeConnection } from './use-realtime-connection';

export function useAttendanceQrRealtime() {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();
  const enabled = queryScope?.mode === 'owner';
  const connectionKey = queryScope
    ? `attendance-qr:${queryScope.sessionEpoch}`
    : 'attendance-qr:disabled';

  const configureConnection = useCallback(
    (connection: HubConnection) => {
      const receive = (qr: AttendanceQrCode) => {
        if (
          queryScope?.mode !== 'owner' ||
          !isCurrentSessionQueryScope(queryScope)
        ) {
          return;
        }

        queryClient.setQueryData(queryKeys.owner.attendanceQr(queryScope), qr);
      };

      connection.on('QrCodeRefreshed', receive);
      return () => connection.off('QrCodeRefreshed', receive);
    },
    [queryClient, queryScope],
  );

  const refreshAfterConnect = useCallback(async () => {
    if (
      queryScope?.mode !== 'owner' ||
      !isCurrentSessionQueryScope(queryScope)
    ) {
      throw new Error('The attendance session scope is no longer current.');
    }

    // The server may have rotated the code while the app was offline or in
    // the background, so every resumed connection reconciles with REST.
    await Promise.allSettled([
      queryClient.invalidateQueries({
        queryKey: queryKeys.owner.attendanceQr(queryScope),
      }),
    ]);
  }, [queryClient, queryScope]);

  const realtime = useRealtimeConnection({
    configureConnection,
    connectionKey,
    connectionName: 'attendance-qr',
    enabled,
    onConnected: refreshAfterConnect,
    path: '/hubs/attendance-qr',
  });

  return {
    connected: realtime.connected,
    phase: realtime.snapshot.phase,
    retryNow: realtime.retryNow,
    status: getRealtimeStatus(realtime.snapshot.phase),
  };
}
