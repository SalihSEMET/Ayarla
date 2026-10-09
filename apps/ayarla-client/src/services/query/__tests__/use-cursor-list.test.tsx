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
      await hook.rerender({ scope: 'a' });
      expect(hook.result.current.pageNumber).toBe(1);
      await waitFor(() => expect(hook.result.current.data).toEqual(['first']));
    } finally { await hook.unmount(); client.clear(); }
  });

  it('hides cached private rows when the current page refetch fails', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const fetchPage = jest.fn().mockResolvedValueOnce({ items: ['private'], nextCursor: 'seek', hasMore: true })
      .mockRejectedValue(new Error('Access denied'));
    const wrapper = ({ children }: PropsWithChildren) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;
    const hook = await renderHook(() => useCursorList({ queryKey: ['session', 'a', 'list'], queryFn: fetchPage }), { wrapper });
    try {
      await waitFor(() => expect(hook.result.current.data).toEqual(['private']));
      await act(async () => { await hook.result.current.refetch(); });
      await waitFor(() => expect(hook.result.current.isError).toBe(true));
      expect(hook.result.current.data).toBeUndefined();
      expect(hook.result.current.hasNext).toBe(false);
    } finally { await hook.unmount(); client.clear(); }
  });
});
