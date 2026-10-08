import type { CalendarFile } from '@/services/api/operations-api';

export async function shareCalendar(calendar: CalendarFile) {
  if (!/^[a-zA-Z0-9-]+\.ics$/.test(calendar.fileName)) throw new Error('Geçersiz takvim dosyası.');
  const url = URL.createObjectURL(new Blob([calendar.content], { type: 'text/calendar;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url; link.download = calendar.fileName;
  document.body.appendChild(link);
  link.click(); link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
