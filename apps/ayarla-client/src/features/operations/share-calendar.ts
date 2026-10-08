import { File, Paths } from 'expo-file-system';
import * as Sharing from 'expo-sharing';

import type { CalendarFile } from '@/services/api/operations-api';

export async function shareCalendar(calendar: CalendarFile) {
  if (!/^[a-zA-Z0-9-]+\.ics$/.test(calendar.fileName)) throw new Error('Geçersiz takvim dosyası.');
  if (!await Sharing.isAvailableAsync()) throw new Error('Bu cihaz dosya paylaşımını desteklemiyor.');
  const file = new File(Paths.cache, calendar.fileName);
  try {
    file.create({ overwrite: true });
    file.write(calendar.content);
    await Sharing.shareAsync(file.uri, { mimeType: 'text/calendar', UTI: 'public.calendar-event', dialogTitle: 'Randevuyu takvime aktar' });
  } finally { if (file.exists) file.delete(); }
}
