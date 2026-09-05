import { HubConnectionState } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useRef, useState } from 'react';

import type { ChatMessage } from '@/services/api/contracts';
import { queryKeys } from '@/services/query/query-keys';
import {
  isCurrentSessionQueryScope,
  useOptionalSessionQueryScope,
} from '@/services/query/use-session-query-scope';

import { createHubConnection } from './connection-factory';

export function useChatRealtime(conversationId: string) {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();
  const connectionRef = useRef<ReturnType<typeof createHubConnection> | null>(null);
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    if (!queryScope || !conversationId) return;

    let active = true;
    const conversationsKey = queryKeys.chat.conversations(queryScope);
    const messagesKey = queryKeys.chat.messages(queryScope, conversationId);
    const connection = createHubConnection('/hubs/chat');
    connectionRef.current = connection;
    const receive = (message: ChatMessage) => {
      if (!isCurrentSessionQueryScope(queryScope)) return;
      queryClient.setQueryData<ChatMessage[]>(
        messagesKey,
        (current = []) =>
          current.some(
            (item) =>
              item.messageId === message.messageId ||
              item.clientMessageId === message.clientMessageId,
          )
            ? current
            : [...current, message],
      );
      void queryClient.invalidateQueries({ queryKey: conversationsKey });
    };
    const join = async () => {
      await connection.invoke('JoinConversation', conversationId);
      if (active && isCurrentSessionQueryScope(queryScope)) setConnected(true);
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
  }, [conversationId, queryClient, queryScope]);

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
