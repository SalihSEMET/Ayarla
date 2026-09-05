import { createAppQueryClient } from '../query-client';
import { queryKeys, type SessionQueryScope } from '../query-keys';
import { clearSessionQueryBoundary } from '../session-query-boundary';

const userAScope: SessionQueryScope = {
  mode: 'customer',
  sessionEpoch: 1,
  tenantId: null,
  userId: 'user-a',
};

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((resolvePromise) => {
    resolve = resolvePromise;
  });
  return { promise, resolve };
}

describe('clearSessionQueryBoundary', () => {
  it('cancels user A work before logout and cannot expose it to user B', async () => {
    const queryClient = createAppQueryClient();
    const oldRequest = deferred<readonly string[]>();
    const oldKey = queryKeys.customer.appointments(userAScope);
    const userBKey = queryKeys.customer.appointments({
      ...userAScope,
      sessionEpoch: 3,
      userId: 'user-b',
    });
    const publicKey = queryKeys.public.business.detail('business-1');
    let oldRequestWasAborted = false;

    queryClient.setQueryData(publicKey, { name: 'Public business' });
    queryClient.setQueryData(queryKeys.device.notificationPermission, 'granted');
    queryClient.getMutationCache().build(queryClient, {
      gcTime: Infinity,
      mutationFn: async () => 'private-result',
      mutationKey: ['session', 'private-mutation'],
    });
    const oldFetch = queryClient.fetchQuery({
      queryFn: async ({ signal }) => {
        signal.addEventListener('abort', () => {
          oldRequestWasAborted = true;
        });
        return oldRequest.promise;
      },
      queryKey: oldKey,
    });

    await clearSessionQueryBoundary(queryClient);
    queryClient.setQueryData(userBKey, ['user-b-appointment']);
    oldRequest.resolve(['user-a-appointment']);
    await expect(oldFetch).rejects.toBeDefined();

    expect(oldRequestWasAborted).toBe(true);
    expect(queryClient.getQueryData(oldKey)).toBeUndefined();
    expect(queryClient.getQueryData(userBKey)).toEqual(['user-b-appointment']);
    expect(queryClient.getQueryData(publicKey)).toEqual({
      name: 'Public business',
    });
    expect(
      queryClient.getQueryData(queryKeys.device.notificationPermission),
    ).toBe('granted');
    expect(queryClient.getMutationCache().getAll()).toHaveLength(0);
    queryClient.clear();
  });

  it('removes tenant A data before tenant B becomes active', async () => {
    const queryClient = createAppQueryClient();
    const tenantAKey = queryKeys.owner.stats.range(
      {
        ...userAScope,
        mode: 'owner',
        tenantId: 'tenant-a',
      },
      '2030-01-01',
      '2030-01-31',
    );
    const tenantBKey = queryKeys.owner.stats.range(
      {
        ...userAScope,
        mode: 'owner',
        sessionEpoch: 2,
        tenantId: 'tenant-b',
      },
      '2030-01-01',
      '2030-01-31',
    );

    queryClient.setQueryData(tenantAKey, { revenue: 100 });
    await clearSessionQueryBoundary(queryClient);
    queryClient.setQueryData(tenantBKey, { revenue: 200 });

    expect(queryClient.getQueryData(tenantAKey)).toBeUndefined();
    expect(queryClient.getQueryData(tenantBKey)).toEqual({ revenue: 200 });
    queryClient.clear();
  });
});
