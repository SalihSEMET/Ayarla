export function isValidDateKey(value: string) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const [year, month, day] = value.split('-').map(Number);
  if (!year || year < 1 || !month || !day) return false;
  const date = new Date(`${value}T12:00:00Z`);
  return Number.isFinite(date.getTime()) && date.getUTCFullYear() === year &&
    date.getUTCMonth() + 1 === month && date.getUTCDate() === day;
}

export function isValidTimeKey(value: string) {
  return /^(?:[01]\d|2[0-3]):[0-5]\d$/.test(value);
}

// Turkish grouping/decimal notation and ungrouped API-style decimals are accepted.
// Ambiguous single dots with three trailing digits are grouping, never fractional money.
export function parseMoneyInput(value: string): number {
  const text = value.trim().replace(/\s|₺/g, '');
  let normalized: string;
  if (/^\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$/.test(text)) {
    normalized = text.replace(/\./g, '').replace(',', '.');
  } else if (/^\d+(?:[,.]\d{1,2})?$/.test(text)) {
    normalized = text.replace(',', '.');
  } else {
    return Number.NaN;
  }
  const number = Number(normalized);
  return Number.isFinite(number) && number <= 999999999.99 ? number : Number.NaN;
}

export function formatMoneyInput(value: number) {
  return value.toFixed(2).replace('.', ',');
}
