import {
  getNextSessionEpoch,
  queryKeys,
  type SessionQueryIdentity,
  type SessionQueryScope,
} from '../query-keys';

const ownerScope: SessionQueryScope = {
  mode: 'owner',
  sessionEpoch: 4,
  tenantId: 'tenant-a',
  userId: 'user-a',
};

describe('queryKeys', () => {
  it('isolates sensitive data by session epoch, user, tenant, and mode', () => {
    const baseKey = queryKeys.chat.conversations(ownerScope);

    for (const changedScope of [
      { ...ownerScope, sessionEpoch: 5 },
      { ...ownerScope, userId: 'user-b' },
      { ...ownerScope, tenantId: 'tenant-b' },
      { ...ownerScope, mode: 'customer' as const },
    ]) {
      expect(queryKeys.chat.conversations(changedScope)).not.toEqual(baseKey);
    }
  });

  it('keeps scoped prefixes compatible with targeted invalidation', () => {
    const statsKey = queryKeys.owner.stats.range(
      ownerScope,
      '2030-01-01',
      '2030-01-31',
    );
    const statsPrefix = queryKeys.owner.stats.all(ownerScope);

    expect(statsKey.slice(0, statsPrefix.length)).toEqual(statsPrefix);
    expect(queryKeys.session.scope(ownerScope).slice(0, 1)).toEqual(
      queryKeys.session.all,
    );
  });

  it('keeps public and device keys independent from the active session', () => {
    expect(queryKeys.public.business.detail('business-1')).toEqual([
      'public',
      'business',
      'business-1',
    ]);
    expect(queryKeys.device.notificationPermission).toEqual([
      'device',
      'notification-permission',
    ]);
  });
});

describe('getNextSessionEpoch', () => {
  const identity: SessionQueryIdentity = {
    mode: 'owner',
    tenantId: 'tenant-a',
    userId: 'user-a',
  };

  it('preserves the epoch for a normal same-scope token refresh', () => {
    expect(getNextSessionEpoch(7, identity, { ...identity })).toBe(7);
  });

  it.each([
    { label: 'identity', nextIdentity: { ...identity, userId: 'user-b' } },
    { label: 'tenant', nextIdentity: { ...identity, tenantId: 'tenant-b' } },
    {
      label: 'mode',
      nextIdentity: { ...identity, mode: 'customer' as const },
    },
  ])('increments the epoch at a $label boundary', ({ nextIdentity }) => {
    expect(getNextSessionEpoch(7, identity, nextIdentity)).toBe(8);
  });

  it('increments only when crossing an anonymous boundary', () => {
    expect(getNextSessionEpoch(7, identity, null)).toBe(8);
    expect(getNextSessionEpoch(7, null, identity)).toBe(8);
    expect(getNextSessionEpoch(7, null, null)).toBe(7);
  });
});
