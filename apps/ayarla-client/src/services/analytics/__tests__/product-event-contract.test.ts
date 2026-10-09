import { parseProductEvent, productAnalyticsEnabled } from '../product-event-contract';

describe('product event contract (deferred)', () => {
  const safe = { schemaVersion: 1, event: 'booking.completed', platform: 'web', surface: 'customer', outcome: 'success' };

  it('is disabled and admits only the fixed anonymous contract', () => {
    expect(productAnalyticsEnabled).toBe(false);
    expect(parseProductEvent(safe)).toEqual(safe);
    expect(parseProductEvent({ ...safe, schemaVersion: 2 })).toBeNull();
    expect(parseProductEvent({ ...safe, event: 'arbitrary.free_text' })).toBeNull();
  });

  it.each(['email', 'userId', 'tenantId', 'body', 'coordinates', 'search', 'token', 'url', 'timestamp', 'properties'])(
    'rejects additional %s rather than forwarding it', key => {
      expect(parseProductEvent({ ...safe, [key]: 'must-not-leave-device' })).toBeNull();
    },
  );
  it('rejects unconstrained dimension values and malformed payloads', () => {
    expect(parseProductEvent({ ...safe, surface: 'private business name' })).toBeNull();
    expect(parseProductEvent(null)).toBeNull();
    expect(parseProductEvent([])).toBeNull();
  });
});
