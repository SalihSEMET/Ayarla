import { HubConnectionState } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useRef, useState } from 'react';

import type { ChatMessage } from '@/services/api/contracts';
import { useSessionStore } from '@/services/session/session-store';

import { createHubConnection } from './connection-factory';

export function useChatRealtime(conversationId: string) {
  const queryClient = useQueryClient();
  const authenticated = useSessionStore((state) => state.status === 'authenticated');
  const userId = useSessionStore((state) => state.session?.userId);
  const connectionRef = useRef<ReturnType<typeof createHubConnection> | null>(null);
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    if (!authenticated || !conversationId || !userId) return;

    let active = true;
    const connection = createHubConnection('/hubs/chat');
    connectionRef.current = connection;
    const receive = (message: ChatMessage) => {
      queryClient.setQueryData<ChatMessage[]>(
        ['chat', conversationId, 'messages'],
        (current = []) =>
          current.some(
            (item) =>
              item.messageId === message.messageId ||
              item.clientMessageId === message.clientMessageId,
          )
            ? current
            : [...current, message],
      );
      void queryClient.invalidateQueries({ queryKey: ['customer', 'conversations'] });
    };
    const join = async () => {
      await connection.invoke('JoinConversation', conversationId);
      if (active) setConnected(true);
    };

    connection.on('MessageReceived', receive);
    connection.on('MessageAcknowledged', receive);
    connection.onreconnecting(() => {
      if (active) setConnected(false);
    });
    connection.onreconnected(() => {
      void join().catch(() => {
        if (active) setConnected(false);
      });
    });
    connection.onclose(() => {
      if (active) setConnected(false);
    });
    void connection
      .start()
      .then(join)
      .catch(() => {
        if (active) setConnected(false);
      });

    return () => {
      active = false;
      connection.off('MessageReceived', receive);
      connection.off('MessageAcknowledged', receive);
      connectionRef.current = null;
      void connection.stop();
    };
  }, [authenticated, conversationId, queryClient, userId]);

  const sendMessage = useCallback(
    async (clientMessageId: string, body: string) => {
      const connection = connectionRef.current;
      if (!connection || connection.state !== HubConnectionState.Connected) {
        return false;
      }
      try {
        await connection.invoke('SendMessage', conversationId, {
          body,
          clientMessageId,
        });
        return true;
      } catch {
        setConnected(false);
        return false;
      }
    },
    [conversationId],
  );

  return { connected, sendMessage };
}
