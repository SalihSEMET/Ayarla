import { normalizeSelectSearch } from '../app-select-field';

describe('app select field search', () => {
  it('normalizes Turkish casing and surrounding whitespace', () => {
    expect(normalizeSelectSearch('  İSTANBUL ')).toBe('istanbul');
    expect(normalizeSelectSearch('IĞDIR')).toBe('ığdır');
  });
});
