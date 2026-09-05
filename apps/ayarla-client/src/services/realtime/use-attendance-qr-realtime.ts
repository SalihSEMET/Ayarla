import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';

import type { AttendanceQrCode } from '@/services/api/contracts';
import { queryKeys } from '@/services/query/query-keys';
import {
  isCurrentSessionQueryScope,
  useOptionalSessionQueryScope,
} from '@/services/query/use-session-query-scope';

import { createHubConnection } from './connection-factory';

export function useAttendanceQrRealtime() {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    if (queryScope?.mode !== 'owner') return;
    let active = true;
    const attendanceQrKey = queryKeys.owner.attendanceQr(queryScope);
    const connection = createHubConnection('/hubs/attendance-qr');
    const receive = (qr: AttendanceQrCode) => {
      if (!isCurrentSessionQueryScope(queryScope)) return;
      queryClient.setQueryData(attendanceQrKey, qr);
    };
    connection.on('QrCodeRefreshed', receive);
    connection.onreconnecting(() => active && setConnected(false));
    connection.onreconnected(() => active && setConnected(true));
    connection.onclose(() => active && setConnected(false));
    void connection
      .start()
      .then(
        () =>
          active && isCurrentSessionQueryScope(queryScope) && setConnected(true),
      )
      .catch(() => active && setConnected(false));

    return () => {
      active = false;
      connection.off('QrCodeRefreshed', receive);
      void connection.stop();
    };
  }, [queryClient, queryScope]);

  return connected;
}
