import { getSessionHome, inferSessionMode } from '../session-routing';

describe('session routing', () => {
  it('prioritizes tenant roles over the global customer role', () => {
    expect(
      inferSessionMode('tenant-1', ['Customer', 'BusinessOwner'], 1),
    ).toBe('owner');
    expect(inferSessionMode('tenant-1', ['Customer', 'Employee'], 1)).toBe(
      'employee',
    );
  });

  it('requires access selection when multiple tenants are available', () => {
    expect(inferSessionMode(null, ['Customer'], 2)).toBe('selection');
    expect(getSessionHome('selection')).toBe('/select-access');
  });

  it('routes platform administrators independently', () => {
    expect(inferSessionMode(null, ['SuperAdmin'], 0)).toBe('admin');
    expect(getSessionHome('admin')).toBe('/admin');
  });
});
