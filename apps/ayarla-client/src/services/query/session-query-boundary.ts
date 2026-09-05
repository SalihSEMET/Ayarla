import type { QueryClient } from '@tanstack/react-query';

import { appQueryClient } from './query-client';
import { queryKeys } from './query-keys';

/**
 * Cancels and removes every session-scoped query before an identity, tenant,
 * or access-mode boundary is published. Public and device-scoped data remain
 * available because they intentionally live outside the session key root.
 */
export async function clearSessionQueryBoundary(
  queryClient: QueryClient = appQueryClient,
) {
  try {
    await queryClient.cancelQueries(
      { queryKey: queryKeys.session.all, type: 'all' },
      { silent: true },
    );
  } finally {
    queryClient.removeQueries({
      queryKey: queryKeys.session.all,
      type: 'all',
    });
    // Mutation variables and responses can contain session-owned data. This
    // removes them from the cache; authenticatedRequest separately guards
    // late network completions before consumer callbacks receive a result.
    queryClient.getMutationCache().clear();
  }
}
