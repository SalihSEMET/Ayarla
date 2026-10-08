import { useQuery } from '@tanstack/react-query';

import { marketplaceApi } from '@/services/api/marketplace-api';
import { queryKeys } from '@/services/query/query-keys';
import { useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useSessionStore } from '@/services/session/session-store';

export function useMarketplaceLibrary() {
  const scope = useOptionalSessionQueryScope();
  const status = useSessionStore(s => s.status);
  const customer = status === 'authenticated' && scope?.mode === 'customer';
  return useQuery({ queryKey: scope ? queryKeys.marketplace.library(scope) : ['public', 'guest-library'],
    queryFn: ({ signal }) => marketplaceApi.library(signal), enabled: customer, staleTime: 0 });
}
