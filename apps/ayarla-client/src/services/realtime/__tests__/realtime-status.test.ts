import { getRealtimeStatus } from '../realtime-status';

describe('getRealtimeStatus', () => {
  it.each([
    ['background', 'Arka planda', 'neutral'],
    ['connected', 'Canlı', 'success'],
    ['connecting', 'Bağlanıyor', 'info'],
    ['failed', 'Canlı bağlantı yok', 'danger'],
    ['offline', 'Çevrimdışı', 'neutral'],
    ['reconnecting', 'Yeniden bağlanıyor', 'warning'],
    ['stopped', 'REST yedeği', 'neutral'],
  ] as const)('maps %s to a visible Turkish state', (phase, label, tone) => {
    expect(getRealtimeStatus(phase)).toEqual({ label, tone });
  });
});
