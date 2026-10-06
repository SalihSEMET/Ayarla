import type { InfiniteData, QueryClient } from '@tanstack/react-query';

import type { ChatMessage } from '@/services/api/contracts';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';

export type MessageCursor = { beforeUtc: string; beforeMessageId: string } | null;
export type MessageTimeline = InfiniteData<ChatMessage[], MessageCursor>;

export function appendChatMessage(client: QueryClient, scope: SessionQueryScope, conversationId: string, message: ChatMessage) {
  const append = (current: ChatMessage[]) => current.some(item =>
    item.messageId === message.messageId || item.clientMessageId === message.clientMessageId)
    ? current : [...current, message];
  client.setQueryData<ChatMessage[]>(queryKeys.chat.messages(scope, conversationId), (current = []) => append(current));
  // Do not initialize an infinite query without its server cursor/page parameters.
  client.setQueryData<MessageTimeline>(queryKeys.chat.timeline(scope, conversationId), current =>
    current?.pages[0] ? { ...current, pages: [append(current.pages[0]), ...current.pages.slice(1)] } : current);
}
