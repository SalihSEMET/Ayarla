import { formatDateLabel, formatTime, getDateKey } from '../formatters';
import { formatMoneyInput, isValidDateKey, isValidTimeKey, parseMoneyInput } from '../input-values';

describe('business calendar and localized input contracts', () => {
  it.each(['2024-02-29', '2030-12-31'])('accepts calendar date %s', value => expect(isValidDateKey(value)).toBe(true));
  it.each(['2026-02-29', '2026-04-31', '2026-13-01', '0000-01-01', '2026-1-01', ''])('rejects impossible date %s', value => expect(isValidDateKey(value)).toBe(false));
  it.each(['00:00', '23:59', '09:15'])('accepts time %s', value => expect(isValidTimeKey(value)).toBe(true));
  it.each(['24:00', '12:60', '9:15', '', '25:01'])('rejects time %s', value => expect(isValidTimeKey(value)).toBe(false));
  it.each([['1.000,50', 1000.5], ['1.000', 1000], ['1.000.000,99', 1000000.99], ['1000,50', 1000.5], ['1000.50', 1000.5], ['₺ 25,75', 25.75], ['0', 0]] as const)
    ('parses money %s', (text, amount) => expect(parseMoneyInput(text)).toBe(amount));
  it.each(['-1', '1e3', '1,234', '1.23.456', '1,000.50', 'Infinity', '', '1000000000'])('rejects ambiguous/invalid money %s', value => expect(Number.isNaN(parseMoneyInput(value))).toBe(true));
  it('round-trips editable Turkish decimals', () => expect(parseMoneyInput(formatMoneyInput(1250.75))).toBe(1250.75));
  it('uses the business time zone at a day boundary', () => {
    expect(getDateKey(new Date('2030-01-01T22:30:00Z'), 'Europe/Istanbul')).toBe('2030-01-02');
    expect(formatTime('2030-01-01T22:30:00Z', 'Europe/Istanbul')).toBe('01:30');
  });
  it('does not reinterpret calendar labels in distant time zones', () => {
    expect(formatDateLabel('2030-01-02', 'Pacific/Kiritimati')).toBe(formatDateLabel('2030-01-02', 'America/Los_Angeles'));
  });
});
