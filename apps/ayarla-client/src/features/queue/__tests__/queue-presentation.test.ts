import { QueueEntryStatus } from '@/services/api/contracts';

import { isActiveQueueStatus, queueStatusDetails } from '../queue-presentation';

describe('queue lifecycle presentation', () => {
  it('distinguishes a period expiry from a missed call in queue history', () => {
    expect(queueStatusDetails[QueueEntryStatus.Expired].label).toBe('Sıra dönemi sona erdi');
    expect(queueStatusDetails[QueueEntryStatus.NoShow].label).toBe('Çağrıya gelmedi');
    expect(isActiveQueueStatus(QueueEntryStatus.Expired)).toBe(false);
    expect(isActiveQueueStatus(QueueEntryStatus.NoShow)).toBe(false);
  });

  it.each([QueueEntryStatus.Waiting, QueueEntryStatus.Called, QueueEntryStatus.Serving])(
    'keeps %s in the customer active queue list', (status) => {
      expect(isActiveQueueStatus(status)).toBe(true);
    },
  );
});
