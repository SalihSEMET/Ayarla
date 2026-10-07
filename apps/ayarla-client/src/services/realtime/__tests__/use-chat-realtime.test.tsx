import { HubConnectionState, type HubConnection } from '@microsoft/signalr';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook } from '@testing-library/react-native';
import type { PropsWithChildren } from 'react';

import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';

import { useChatRealtime } from '../use-chat-realtime';
import {
  useRealtimeConnection,
  type UseRealtimeConnectionOptions,
} from '../use-realtime-connection';

jest.mock('../../query/use-session-query-scope', () => ({
  isCurrentSessionQueryScope: jest.fn(() => true),
  useOptionalSessionQueryScope: jest.fn(),
}));
jest.mock('../use-realtime-connection', () => ({
  useRealtimeConnection: jest.fn(),
}));

const scope: SessionQueryScope = {
  mode: 'customer',
  sessionEpoch: 4,
  tenantId: null,
  userId: 'user-a',
};

type Handler = (...args: never[]) => void;

function createConnection() {
  const handlers = new Map<string, Handler>();
  const connection = {
    invoke: jest.fn(() => Promise.resolve()),
    off: jest.fn((eventName: string) => handlers.delete(eventName)),
    on: jest.fn((eventName: string, handler: Handler) => {
      handlers.set(eventName, handler);
    }),
    state: HubConnectionState.Connected,
  } as unknown as HubConnection;

  return { connection, handlers };
}

describe('useChatRealtime', () => {
  const isCurrentSessionQueryScope = jest.requireMock(
    '../../query/use-session-query-scope',
  ).isCurrentSessionQueryScope as jest.Mock;
  const useOptionalSessionQueryScope = jest.requireMock(
    '../../query/use-session-query-scope',
  ).useOptionalSessionQueryScope as jest.Mock;

  beforeEach(() => {
    jest.clearAllMocks();
    isCurrentSessionQueryScope.mockReturnValue(true);
    useOptionalSessionQueryScope.mockReturnValue(scope);
  });

  it('rejoins and reconciles chat data before reporting recovery complete', async () => {
    const queryClient = new QueryClient();
    const invalidateQueries = jest.spyOn(queryClient, 'invalidateQueries');
    const { connection, handlers } = createConnection();
    const retryNow = jest.fn();
    jest.mocked(useRealtimeConnection).mockReturnValue({
      connected: true,
      connection,
      retryNow,
      snapshot: {
        attempt: null,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connected',
      },
    });
    const wrapper = ({ children }: PropsWithChildren) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    const { result, unmount } = await renderHook(
      () => useChatRealtime('conversation-a'),
      { wrapper },
    );
    const options = jest.mocked(useRealtimeConnection).mock.calls[0]?.[0] as
      | UseRealtimeConnectionOptions
      | undefined;

    expect(options).toMatchObject({
      connectionName: 'chat',
      enabled: true,
      path: '/hubs/chat',
    });
    const removeHandlers = options?.configureConnection?.(connection);
    const received = {
      body: 'Merhaba',
      clientMessageId: 'client-a',
      conversationId: 'conversation-a',
      messageId: 'message-a',
      senderId: 'user-b',
      senderName: 'İşletme',
      sentAtUtc: '2026-09-06T12:00:00Z',
    };

    await act(() => handlers.get('MessageReceived')?.(received as never));
    expect(
      queryClient.getQueryData(
        queryKeys.chat.messages(scope, 'conversation-a'),
      ),
    ).toEqual([received]);

    invalidateQueries.mockClear();
    let resolveInvalidation: () => void = () => undefined;
    const pendingInvalidation = new Promise<void>((resolve) => {
      resolveInvalidation = resolve;
    });
    invalidateQueries.mockReturnValue(pendingInvalidation);
    let recoveryComplete = false;
    let recovery: Promise<void> | undefined;
    await act(async () => {
      recovery = options?.onConnected?.({
        connection,
        source: 'automatic-reconnect',
      }) as Promise<void> | undefined;
      void recovery?.then(() => {
        recoveryComplete = true;
      });
      await Promise.resolve();
    });
    expect(recoveryComplete).toBe(false);
    expect(connection.invoke).toHaveBeenCalledWith(
      'JoinConversation',
      'conversation-a',
    );
    expect(invalidateQueries).toHaveBeenCalledWith({
      queryKey: queryKeys.chat.messages(scope, 'conversation-a'),
    });
    expect(invalidateQueries).toHaveBeenCalledWith({
      queryKey: queryKeys.chat.conversations(scope),
    });
    await act(async () => {
      resolveInvalidation();
      await recovery;
    });
    expect(recoveryComplete).toBe(true);
    expect(result.current?.connected).toBe(true);

    const registeredHandlers = new Map(handlers);
    removeHandlers?.();
    expect(connection.off).toHaveBeenCalledTimes(3);
    for (const event of ['MessageReceived', 'MessageAcknowledged', 'ConversationChanged']) {
      expect(connection.off).toHaveBeenCalledWith(event, registeredHandlers.get(event));
    }
    await unmount();
    queryClient.clear();
  });

  it('falls back to REST and restarts realtime after a send failure', async () => {
    const queryClient = new QueryClient();
    const { connection } = createConnection();
    const retryNow = jest.fn();
    jest.mocked(connection.invoke).mockRejectedValueOnce(new Error('offline'));
    jest.mocked(useRealtimeConnection).mockReturnValue({
      connected: true,
      connection,
      retryNow,
      snapshot: {
        attempt: null,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connected',
      },
    });
    const wrapper = ({ children }: PropsWithChildren) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    const { result, unmount } = await renderHook(
      () => useChatRealtime('conversation-a'),
      { wrapper },
    );

    let sent = true;
    await act(async () => {
      sent = (await result.current?.sendMessage('client-a', 'Mesaj')) ?? true;
    });
    expect(sent).toBe(false);
    expect(retryNow).toHaveBeenCalledTimes(1);
    await unmount();
    queryClient.clear();
  });

  it('rejects an outbound send after the session scope becomes stale', async () => {
    const queryClient = new QueryClient();
    const { connection } = createConnection();
    const retryNow = jest.fn();
    jest.mocked(useRealtimeConnection).mockReturnValue({
      connected: true,
      connection,
      retryNow,
      snapshot: {
        attempt: null,
        failure: null,
        nextRetryAtMilliseconds: null,
        phase: 'connected',
      },
    });
    const wrapper = ({ children }: PropsWithChildren) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );
    const { result, unmount } = await renderHook(
      () => useChatRealtime('conversation-a'),
      { wrapper },
    );
    isCurrentSessionQueryScope.mockReturnValue(false);

    await expect(
      result.current.sendMessage('client-a', 'Gönderilmemeli'),
    ).rejects.toThrow('The chat session scope is no longer current.');
    expect(connection.invoke).not.toHaveBeenCalled();
    expect(retryNow).not.toHaveBeenCalled();

    await unmount();
    queryClient.clear();
  });
});
