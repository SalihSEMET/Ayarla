import { canUseManualAttendanceToken } from '../attendance-build-policy';

describe('manual attendance token build gate', () => {
  it('allows local development and explicitly marked internal builds', () => {
    expect(canUseManualAttendanceToken(true, undefined)).toBe(true);
    expect(canUseManualAttendanceToken(false, true)).toBe(true);
  });
  it.each([undefined, false, 'true', 1])('denies production without a boolean internal flag (%s)', flag => {
    expect(canUseManualAttendanceToken(false, flag)).toBe(false);
  });
});
