import { QueryClient } from '@tanstack/react-query';

import type { ChatMessage } from '@/services/api/contracts';
import { queryKeys } from '@/services/query/query-keys';

import { appendChatMessage, type MessageTimeline } from '../chat-cache';

const scope = { mode: 'customer', sessionEpoch: 1, tenantId: null, userId: 'customer-a' } as const;
const message: ChatMessage = { messageId: 'message-a', clientMessageId: 'request-a', conversationId: 'conversation-a',
  senderId: 'customer-a', senderName: 'Customer', body: 'Hello', sentAtUtc: '2030-01-01T12:00:00Z', isReplay: false };

describe('paginated chat cache', () => {
  it('does not initialize an unloaded timeline', () => {
    const client = new QueryClient();
    appendChatMessage(client, scope, 'conversation-a', message);
    expect(client.getQueryData(queryKeys.chat.timeline(scope, 'conversation-a'))).toBeUndefined();
    client.clear();
  });
  it('deduplicates acknowledgement and preserves older pages/cursors', () => {
    const client = new QueryClient();
    const cursor = { beforeUtc: message.sentAtUtc, beforeMessageId: 'old-a' };
    const older = [{ ...message, messageId: 'old-a', clientMessageId: 'old-request' }];
    client.setQueryData<MessageTimeline>(queryKeys.chat.timeline(scope, 'conversation-a'), { pages: [[], older], pageParams: [null, cursor] });
    appendChatMessage(client, scope, 'conversation-a', message);
    appendChatMessage(client, scope, 'conversation-a', { ...message, isReplay: true });
    appendChatMessage(client, scope, 'conversation-a', older[0]!);
    const timeline = client.getQueryData<MessageTimeline>(queryKeys.chat.timeline(scope, 'conversation-a'));
    expect(timeline?.pages).toEqual([[message], older]);
    expect(timeline?.pageParams).toEqual([null, cursor]);
    client.clear();
  });
});
