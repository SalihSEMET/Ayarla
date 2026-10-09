import { useQuery, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { useState } from 'react';

import type { CursorPage } from '@/services/api/contracts';

// Only one page is rendered. Scope/filter changes start at page one, without
// placeholder data from the old account or old search.
export function useCursorList<T>(options: {
  queryKey: QueryKey;
  queryFn: (cursor: string | undefined, signal: AbortSignal) => Promise<CursorPage<T>>;
  enabled?: boolean;
  refetchInterval?: number;
}) {
  const client = useQueryClient();
  const identity = JSON.stringify(options.queryKey);
  const [position, setPosition] = useState<{ identity: string; previous: (string | undefined)[]; cursor?: string }>({ identity, previous: [] });
  // Remember the reset as well: A -> B -> A must not resurrect A's old page.
  if (position.identity !== identity) setPosition({ identity, previous: [] });
  const current = position.identity === identity ? position : { identity, previous: [], cursor: undefined };
  const key = [...options.queryKey, 'cursor-page', current.cursor ?? null];
  const query = useQuery({
    enabled: options.enabled,
    queryFn: ({ signal }) => options.queryFn(current.cursor, signal),
    queryKey: key,
    refetchInterval: options.refetchInterval,
    refetchIntervalInBackground: false,
    gcTime: 60_000,
  });
  return {
    ...query,
    // Refetch authorization failures must not leave cached private rows visible.
    data: query.isError ? undefined : query.data?.items,
    pageNumber: current.previous.length + 1,
    hasPrevious: current.previous.length > 0,
    hasNext: !query.isError && Boolean(query.data?.nextCursor),
    previous: () => setPosition({ identity, cursor: current.previous.at(-1), previous: current.previous.slice(0, -1) }),
    next: () => {
      if (!query.isFetching && query.data?.nextCursor)
        setPosition({ identity, cursor: query.data.nextCursor, previous: [...current.previous, current.cursor] });
    },
    restart: () => {
      setPosition({ identity, previous: [] });
      void client.invalidateQueries({ queryKey: options.queryKey });
    },
    pageQueryKey: key,
  };
}
