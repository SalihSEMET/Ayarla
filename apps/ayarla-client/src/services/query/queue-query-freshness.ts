import type { QueryClient, QueryKey } from '@tanstack/react-query';

import { ApiError } from '@/services/api/api-client';

export const queueForegroundFreshness = {
  refetchInterval: 30_000,
  refetchIntervalInBackground: false,
} as const;

export async function refreshQueueQueriesAfterConflict({
  error,
  queryClient,
  queryKeys,
}: {
  error: unknown;
  queryClient: QueryClient;
  queryKeys: readonly QueryKey[];
}) {
  if (!(error instanceof ApiError) || error.status !== 409) return false;

  await Promise.all(
    queryKeys.map((queryKey) =>
      queryClient.invalidateQueries({ exact: true, queryKey, refetchType: 'active' }),
    ),
  );
  return true;
}
