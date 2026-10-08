import { useMutation, useQueryClient } from '@tanstack/react-query';

import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';

export function useOperationMutation<T = void>(action: (value: T) => Promise<unknown>, done?: () => void) {
  const client = useQueryClient();
  const scope = useSessionQueryScope();
  const refresh = () => Promise.all([
    queryKeys.operations.all(scope), queryKeys.owner.all(scope), queryKeys.employee.all(scope),
    queryKeys.customer.all(scope), queryKeys.queue.all(scope), queryKeys.inbox.all(scope), queryKeys.marketplace.all(scope), ['public'],
  ].map(queryKey => client.invalidateQueries({ queryKey })));
  return useMutation({ mutationFn: (value: T) => {
    if (!isCurrentSessionQueryScope(scope)) throw new Error('Çalışma alanı değişti. İşlemi yeniden başlat.');
    return action(value);
  }, onSuccess: async () => {
    if (!isCurrentSessionQueryScope(scope)) return;
    await refresh(); done?.();
  }, onError: async () => { if (isCurrentSessionQueryScope(scope)) await refresh(); } });
}
