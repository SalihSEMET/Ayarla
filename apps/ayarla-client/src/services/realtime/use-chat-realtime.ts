import { HubConnectionState, type HubConnection } from '@microsoft/signalr';
import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';

import type { ChatMessage } from '@/services/api/contracts';
import { queryKeys } from '@/services/query/query-keys';
import {
  isCurrentSessionQueryScope,
  useOptionalSessionQueryScope,
} from '@/services/query/use-session-query-scope';

import { appendChatMessage } from './chat-cache';
import { getRealtimeStatus } from './realtime-status';
import { useRealtimeConnection } from './use-realtime-connection';

export function useChatRealtime(conversationId: string) {
  const queryClient = useQueryClient();
  const queryScope = useOptionalSessionQueryScope();
  const enabled = Boolean(queryScope && conversationId);
  const connectionKey = queryScope
    ? `chat:${queryScope.sessionEpoch}:${conversationId}`
    : 'chat:disabled';

  const configureConnection = useCallback(
    (connection: HubConnection) => {
      const receive = (message: ChatMessage) => {
        if (!queryScope || !isCurrentSessionQueryScope(queryScope)) return;

        appendChatMessage(queryClient, queryScope, conversationId, message);
        void queryClient.invalidateQueries({
          queryKey: queryKeys.chat.conversations(queryScope),
        });
      };

      connection.on('MessageReceived', receive);
      const changed = (event: { conversationId: string }) => {
        if (!queryScope || !isCurrentSessionQueryScope(queryScope) || event.conversationId !== conversationId) return;
        void queryClient.invalidateQueries({ queryKey: queryKeys.chat.messages(queryScope, conversationId) });
        void queryClient.invalidateQueries({ queryKey: queryKeys.chat.conversations(queryScope) });
      };
      connection.on('ConversationChanged', changed);
      connection.on('MessageAcknowledged', receive);
      return () => {
        connection.off('MessageReceived', receive);
        connection.off('ConversationChanged', changed);
        connection.off('MessageAcknowledged', receive);
      };
    },
    [conversationId, queryClient, queryScope],
  );

  const recoverConversation = useCallback(
    async ({ connection }: { connection: HubConnection }) => {
      if (!queryScope || !isCurrentSessionQueryScope(queryScope)) {
        throw new Error('The chat session scope is no longer current.');
      }

      await connection.invoke('JoinConversation', conversationId);
      if (!isCurrentSessionQueryScope(queryScope)) {
        throw new Error('The chat session changed while joining.');
      }

      // A resumed/reconnected channel may have missed both messages and the
      // conversation preview. Refetching both closes that delivery gap.
      await Promise.allSettled([
        queryClient.invalidateQueries({
          queryKey: queryKeys.chat.messages(queryScope, conversationId),
        }),
        queryClient.invalidateQueries({
          queryKey: queryKeys.chat.conversations(queryScope),
        }),
      ]);
    },
    [conversationId, queryClient, queryScope],
  );

  const realtime = useRealtimeConnection({
    configureConnection,
    connectionKey,
    connectionName: 'chat',
    enabled,
    onConnected: recoverConversation,
    path: '/hubs/chat',
  });
  const { connected, connection, retryNow, snapshot } = realtime;

  const sendMessage = useCallback(
    async (clientMessageId: string, body: string) => {
      if (!queryScope || !isCurrentSessionQueryScope(queryScope)) {
        throw new Error('The chat session scope is no longer current.');
      }

      if (
        !connected ||
        connection.state !== HubConnectionState.Connected
      ) {
        return false;
      }

      try {
        await connection.invoke('SendMessage', conversationId, {
          body,
          clientMessageId,
        });
        return true;
      } catch {
        retryNow();
        return false;
      }
    },
    [connected, connection, conversationId, queryScope, retryNow],
  );

  return {
    connected,
    phase: snapshot.phase,
    retryNow,
    sendMessage,
    status: getRealtimeStatus(snapshot.phase),
  };
}
