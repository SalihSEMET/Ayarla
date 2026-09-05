import type { RealtimeConnectionPhase } from './realtime-connection-controller';

export type RealtimeStatusTone =
  | 'danger'
  | 'info'
  | 'neutral'
  | 'success'
  | 'warning';

export type RealtimeStatus = Readonly<{
  label: string;
  tone: RealtimeStatusTone;
}>;

export function getRealtimeStatus(phase: RealtimeConnectionPhase): RealtimeStatus {
  switch (phase) {
    case 'connected':
      return { label: 'Canlı', tone: 'success' };
    case 'connecting':
      return { label: 'Bağlanıyor', tone: 'info' };
    case 'reconnecting':
      return { label: 'Yeniden bağlanıyor', tone: 'warning' };
    case 'offline':
      return { label: 'Çevrimdışı', tone: 'neutral' };
    case 'background':
      return { label: 'Arka planda', tone: 'neutral' };
    case 'failed':
      return { label: 'Canlı bağlantı yok', tone: 'danger' };
    case 'stopped':
      return { label: 'REST yedeği', tone: 'neutral' };
  }
}
