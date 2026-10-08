import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook, waitFor } from '@testing-library/react-native';
import type { PropsWithChildren } from 'react';

import { useCursorList } from '../use-cursor-list';

describe('cursor list boundaries (deferred)', () => {
  beforeAll(() => notifyManager.setScheduler(callback => queueMicrotask(callback)));
  afterAll(() => notifyManager.setScheduler(callback => setTimeout(callback, 0)));

  it('renders one page, returns to previous, and resets on scope/filter change', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const fetchPage = jest.fn(async (cursor: string | undefined) => ({
      items: [cursor ? 'second' : 'first'], nextCursor: cursor ? null : 'seek', hasMore: !cursor,
    }));
    const wrapper = ({ children }: PropsWithChildren) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;
    const hook = await renderHook(({ scope }: { scope: string }) => useCursorList({
      queryKey: ['session', scope, 'list'], queryFn: fetchPage,
    }), { wrapper, initialProps: { scope: 'a' } });
    try {
      await waitFor(() => expect(hook.result.current.data).toEqual(['first']));
      await act(() => hook.result.current.next());
      await waitFor(() => expect(hook.result.current.data).toEqual(['second']));
      expect(hook.result.current.pageNumber).toBe(2);
      expect(hook.result.current.hasNext).toBe(false);
      await act(() => hook.result.current.previous());
      await waitFor(() => expect(hook.result.current.data).toEqual(['first']));
      await act(() => hook.result.current.next());
      await hook.rerender({ scope: 'b' });
      expect(hook.result.current.pageNumber).toBe(1);
      expect(hook.result.current.data).not.toEqual(['second']);
      await waitFor(() => expect(hook.result.current.data).toEqual(['first']));
      expect(fetchPage).toHaveBeenCalledWith(undefined, expect.any(AbortSignal));
    } finally { hook.unmount(); client.clear(); }
  });
});
