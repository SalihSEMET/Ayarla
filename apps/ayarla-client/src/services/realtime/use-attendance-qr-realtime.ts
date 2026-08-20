import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';

import type { AttendanceQrCode } from '@/services/api/contracts';
import { useSessionStore } from '@/services/session/session-store';

import { createHubConnection } from './connection-factory';

export function useAttendanceQrRealtime() {
  const queryClient = useQueryClient();
  const ownerMode = useSessionStore((state) => state.mode === 'owner');
  const userId = useSessionStore((state) => state.session?.userId);
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    if (!ownerMode || !userId) return;
    let active = true;
    const connection = createHubConnection('/hubs/attendance-qr');
    const receive = (qr: AttendanceQrCode) => {
      queryClient.setQueryData(['owner', 'attendance-qr'], qr);
    };
    connection.on('QrCodeRefreshed', receive);
    connection.onreconnecting(() => active && setConnected(false));
    connection.onreconnected(() => active && setConnected(true));
    connection.onclose(() => active && setConnected(false));
    void connection
      .start()
      .then(() => active && setConnected(true))
      .catch(() => active && setConnected(false));

    return () => {
      active = false;
      connection.off('QrCodeRefreshed', receive);
      void connection.stop();
    };
  }, [ownerMode, queryClient, userId]);

  return connected;
}
