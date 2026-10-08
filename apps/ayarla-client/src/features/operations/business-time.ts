// Date arithmetic must not inherit the browser/device time zone or DST transitions.
export function validDate(value: string) {
  return /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(`${value}T12:00:00Z`)) &&
    new Date(`${value}T12:00:00Z`).toISOString().slice(0, 10) === value;
}
export function addDays(value: string, count: number) {
  if (!validDate(value)) throw new Error('Geçerli bir tarih seç.');
  const date = new Date(`${value}T12:00:00Z`);
  date.setUTCDate(date.getUTCDate() + count);
  return date.toISOString().slice(0, 10);
}
export function weekStart(value: string) {
  if (!validDate(value)) throw new Error('Geçerli bir tarih seç.');
  return addDays(value, -((new Date(`${value}T12:00:00Z`).getUTCDay() + 6) % 7));
}
export function businessDate(zone: string) {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date());
  const part = (name: string) => parts.find(x => x.type === name)!.value;
  return `${part('year')}-${part('month')}-${part('day')}`;
}
export function businessInstant(date: string, time: string, zone: string) {
  if (!validDate(date) || !/^([01]\d|2[0-3]):[0-5]\d$/.test(time)) throw new Error('Geçerli tarih ve saat seç.');
  const wall = Date.parse(`${date}T${time}:00Z`);
  const formatter = new Intl.DateTimeFormat('sv-SE', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' });
  const local = (value: number) => {
    const parts = formatter.formatToParts(new Date(value));
    const p = (name: string) => parts.find(x => x.type === name)!.value;
    return `${p('year')}-${p('month')}-${p('day')}T${p('hour')}:${p('minute')}:${p('second')}`;
  };
  const offsets = new Set([-86400000, 0, 86400000].map(delta => Date.parse(`${local(wall + delta)}Z`) - wall - delta));
  const candidates = [...offsets].map(offset => wall - offset).filter(value => local(value) === `${date}T${time}:00`).sort((a, b) => a - b);
  if (!candidates.length) throw new Error('Bu saat işletmenin saat diliminde mevcut değil (yaz/kış saati geçişi).');
  return new Date(candidates[0]!).toISOString();
}
