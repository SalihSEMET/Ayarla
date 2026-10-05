import type { QueryClient } from '@tanstack/react-query';

import { ApiError } from '@/services/api/api-client';

import { queueForegroundFreshness, refreshQueueQueriesAfterConflict } from '../queue-query-freshness';

describe('queue temporal query freshness', () => {
  it('polls queue state only in the foreground every 30 seconds', () => {
    expect(queueForegroundFreshness).toEqual({
      refetchInterval: 30_000,
      refetchIntervalInBackground: false,
    });
  });

  it('refreshes exact availability and customer queue queries after a conflict', async () => {
    const invalidateQueries = jest.fn().mockResolvedValue(undefined);
    const queryClient = { invalidateQueries } as unknown as QueryClient;
    const queryKeys = [['public', 'queue', 'service-a'], ['session', 'customer-a', 'queues']];

    await expect(refreshQueueQueriesAfterConflict({
      error: new ApiError(409, 'Queue state changed'), queryClient, queryKeys,
    })).resolves.toBe(true);
    expect(invalidateQueries).toHaveBeenCalledTimes(2);
    queryKeys.forEach((queryKey) => {
      expect(invalidateQueries).toHaveBeenCalledWith({ exact: true, queryKey, refetchType: 'active' });
    });
  });

  it.each([new ApiError(400, 'Validation'), new Error('Offline'), { status: 409 }])(
    'preserves other errors without refreshing queues (%p)', async (error) => {
      const invalidateQueries = jest.fn();
      await expect(refreshQueueQueriesAfterConflict({
        error,
        queryClient: { invalidateQueries } as unknown as QueryClient,
        queryKeys: [['queues']],
      })).resolves.toBe(false);
      expect(invalidateQueries).not.toHaveBeenCalled();
    },
  );
});
