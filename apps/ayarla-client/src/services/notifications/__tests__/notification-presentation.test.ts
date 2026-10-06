import { claimNotificationPresentation, forgetNotificationPresentation, getSafeNotificationUrl } from '../notification-presentation';

describe('notification presentation boundaries', () => {
  it('deduplicates the same event per user, not between users', () => {
    const key = `event-${Date.now()}`;
    expect(claimNotificationPresentation('user-a', key)).toBe(true);
    expect(claimNotificationPresentation('user-a', key)).toBe(false);
    expect(claimNotificationPresentation('user-b', key)).toBe(true);
    forgetNotificationPresentation('user-a', key);
    expect(claimNotificationPresentation('user-a', key)).toBe(true);
  });
  it.each(['https://example.com', '//example.com', '/customer/../owner', '/sign-in', '/customer\\appointments', '', null])(
    'rejects unsafe or unauthenticated notification destinations: %s', value => {
      expect(getSafeNotificationUrl(value)).toBeNull();
    });
  it.each(['/notifications', '/customer/appointments', '/owner', '/employee/messages/abc-123'])(
    'allows a bounded app destination: %s', value => {
      expect(getSafeNotificationUrl(value)).toBe(value);
    });
});
