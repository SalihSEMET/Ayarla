import { addDays, businessInstant, validDate, weekStart } from '../business-time';

describe('business wall-clock dates (deferred specifications)', () => {
  it('validates real calendar dates and Monday boundaries', () => {
    expect(validDate('2030-02-30')).toBe(false);
    expect(weekStart('2030-01-06')).toBe('2029-12-31');
    expect(addDays('2028-02-28', 1)).toBe('2028-02-29');
  });
  it('uses the business zone rather than the device zone', () => {
    expect(businessInstant('2030-01-02', '09:00', 'Europe/Istanbul')).toBe('2030-01-02T06:00:00.000Z');
  });
  it('rejects missing DST wall-clock times and chooses the earlier ambiguous instant', () => {
    expect(() => businessInstant('2030-03-10', '02:30', 'America/New_York')).toThrow();
    expect(businessInstant('2030-11-03', '01:30', 'America/New_York')).toBe('2030-11-03T05:30:00.000Z');
  });
});
