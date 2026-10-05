import { QueueEntryStatus, QueuePeriod } from '@/services/api/contracts';

export const queueStatusDetails = {
  [QueueEntryStatus.Waiting]: { label: 'Sırada bekliyor', tone: 'warning' },
  [QueueEntryStatus.Called]: { label: 'Çağrıldı', tone: 'info' },
  [QueueEntryStatus.Serving]: { label: 'Hizmet başladı', tone: 'success' },
  [QueueEntryStatus.Completed]: { label: 'Tamamlandı', tone: 'neutral' },
  [QueueEntryStatus.Cancelled]: { label: 'İptal edildi', tone: 'danger' },
  [QueueEntryStatus.Expired]: { label: 'Sıra dönemi sona erdi', tone: 'neutral' },
  [QueueEntryStatus.NoShow]: { label: 'Çağrıya gelmedi', tone: 'danger' },
} as const;

export const queuePeriodLabels = {
  [QueuePeriod.Daily]: 'Günlük sıra',
  [QueuePeriod.Morning]: 'Sabah sırası',
  [QueuePeriod.Afternoon]: 'Öğleden sonra sırası',
} as const;

export function isActiveQueueStatus(status: QueueEntryStatus) {
  return [QueueEntryStatus.Waiting, QueueEntryStatus.Called, QueueEntryStatus.Serving].includes(status);
}

export function getQueueUnavailableReason(reason: string | null) {
  switch (reason) {
    case 'queue-disabled':
      return 'Bu hizmet için canlı sıra etkin değil.';
    case 'business-closed':
      return 'İşletme şu anda kapalı. Çalışma saatleri içinde tekrar kontrol edebilirsin.';
    case 'employee-unavailable':
      return 'Çalışan şu anda bu hizmet için uygun bir çalışma döneminde değil.';
    case 'queue-full':
      return 'Bu sıra döneminin kontenjanı doldu.';
    default:
      return 'Bu hizmetin canlı sırasına şu anda katılım kapalı.';
  }
}
