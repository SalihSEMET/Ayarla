import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { randomUUID } from 'expo-crypto';
import { useLocalSearchParams, useRouter, type Href } from 'expo-router';
import { useIsFocused } from 'expo-router/react-navigation';
import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { FlatList, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { StatusPill } from '@/components/ui/status-pill';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import type { ChatMessage } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { notificationInboxApi } from '@/services/api/notification-inbox-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { appendChatMessage, type MessageCursor } from '@/services/realtime/chat-cache';
import { realtimeEnvironment } from '@/services/realtime/realtime-environment';
import { useChatRealtime } from '@/services/realtime/use-chat-realtime';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';

export function ConversationScreen() {
  const { conversationId } = useLocalSearchParams<{ conversationId: string }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const focused = useIsFocused();
  const environment = useSyncExternalStore(realtimeEnvironment.subscribe, realtimeEnvironment.getSnapshot, realtimeEnvironment.getSnapshot);
  const userId = useSessionStore((state) => state.session?.userId);
  const [body, setBody] = useState('');
  const list = useRef<FlatList<ChatMessage>>(null);
  const nearNewest = useRef(true);
  const realtime = useChatRealtime(conversationId);
  const conversations = useQuery({
    queryFn: ({ signal }) => customerApi.getConversations(signal),
    queryKey: queryKeys.chat.conversations(queryScope),
  });
  const messages = useInfiniteQuery({
    enabled: Boolean(conversationId),
    initialPageParam: null as MessageCursor,
    getNextPageParam: (page: ChatMessage[]): MessageCursor | undefined => page.length >= 50 && page[0]
      ? { beforeUtc: page[0].sentAtUtc, beforeMessageId: page[0].messageId } : undefined,
    queryFn: ({ signal, pageParam }) =>
      customerApi.getMessages(conversationId, pageParam?.beforeUtc, signal, pageParam?.beforeMessageId),
    queryKey: queryKeys.chat.timeline(queryScope, conversationId),
    refetchInterval: realtime.connected ? false : 10_000,
  });
  const timeline = useMemo(() => {
    const seen = new Set<string>();
    return (messages.data?.pages ?? []).flatMap(page => [...page].reverse()).filter(message => {
      if (seen.has(message.messageId)) return false;
      seen.add(message.messageId);
      return true;
    });
  }, [messages.data]);
  const newestId = timeline[0]?.messageId;
  useEffect(() => {
    if (nearNewest.current) list.current?.scrollToOffset({ offset: 0, animated: false });
  }, [newestId]);
  useEffect(() => {
    if (!focused || !environment.foreground || !conversationId || !messages.data || !isCurrentSessionQueryScope(queryScope)) return;
    const controller = new AbortController();
    void notificationInboxApi.readConversation(conversationId, controller.signal).then(() => {
      if (isCurrentSessionQueryScope(queryScope)) {
        void queryClient.invalidateQueries({ queryKey: queryKeys.inbox.all(queryScope) });
        void queryClient.invalidateQueries({ queryKey: queryKeys.chat.conversations(queryScope) });
      }
    }).catch(() => undefined);
    return () => controller.abort();
  }, [conversationId, messages.data, queryClient, queryScope, focused, environment.foreground]);
  const send = useMutation({
    mutationFn: async (messageBody: string) => {
      const clientMessageId = randomUUID();
      const sentRealtime = await realtime.sendMessage(clientMessageId, messageBody);
      return sentRealtime
        ? null
        : customerApi.sendMessage(conversationId, clientMessageId, messageBody);
    },
    onSuccess: (message) => {
      if (!isCurrentSessionQueryScope(queryScope)) return;
      if (message) {
        appendChatMessage(queryClient, queryScope, conversationId, message);
      }
      nearNewest.current = true;
      list.current?.scrollToOffset({ offset: 0, animated: true });
      void queryClient.invalidateQueries({
        queryKey: queryKeys.chat.conversations(queryScope),
      });
      setBody('');
    },
  });
  const conversation = conversations.data?.find(
    (item) => item.conversationId === conversationId,
  );

  const submit = () => {
    const trimmed = body.trim();
    if (trimmed && !send.isPending) send.mutate(trimmed);
  };

  return (
    <AppScreen scroll={false}>
      <AppTopBar
        backHref={`${getSessionHome(queryScope.mode)}/messages` as Href}
        actions={
          <View style={styles.topActions}>
            <StatusPill
              label={realtime.status.label}
              tone={realtime.status.tone}
            />
          </View>
        }
        eyebrow="Mesajlar"
        title={(queryScope.mode === 'customer' ? conversation?.businessName : conversation?.customerName) ?? 'Konuşma'}
      />
      {realtime.phase === 'failed' ? (
        <AppCard style={styles.realtimeRecovery}>
          <View style={styles.realtimeRecoveryCopy}>
            <AppText variant="bodyStrong">Canlı bağlantı kurulamadı</AppText>
            <AppText muted variant="caption">
              Mesajlar REST üzerinden yenilenmeye devam eder. İstersen canlı bağlantıyı
              şimdi yeniden deneyebilirsin.
            </AppText>
          </View>
          <AppButton
            label="Canlı bağlantıyı yeniden dene"
            onPress={realtime.retryNow}
            variant="secondary"
          />
        </AppCard>
      ) : null}
      {messages.isPending ? <LoadingState label="Mesajlar yükleniyor…" /> : null}
      {messages.isError ? (
          <ErrorState
            message={messages.error instanceof ApiError ? messages.error.message : undefined}
            onRetry={() => void messages.refetch()}
          />
        ) : null}
      {messages.isSuccess && timeline.length === 0 ? (
          <EmptyState
            description="Sorunu yazdığında işletme bu konuşmadan yanıtlayabilir."
            title="İlk mesajı sen gönder"
          />
        ) : null}
      <FlatList
        ref={list}
        inverted
        data={timeline}
        keyExtractor={message => message.messageId}
        style={styles.messages}
        contentContainerStyle={styles.messageContent}
        keyboardShouldPersistTaps="handled"
        keyboardDismissMode="on-drag"
        maintainVisibleContentPosition={{ minIndexForVisible: 0 }}
        onScroll={event => { nearNewest.current = event.nativeEvent.contentOffset.y < 80; }}
        scrollEventThrottle={100}
        ListFooterComponent={messages.hasNextPage ? (
          <AppButton label="Eski mesajları yükle" loading={messages.isFetchingNextPage}
            onPress={() => { if (!messages.isFetching) void messages.fetchNextPage(); }} variant="secondary" />
        ) : null}
        renderItem={({ item: message }) => {
          const mine = message.senderId === userId;
          return (
            <View
              key={message.messageId}
              style={[styles.messageRow, mine && styles.messageRowMine]}>
              <AppCard
                style={[
                  styles.message,
                  {
                    backgroundColor: mine ? theme.primarySoft : theme.surface,
                    borderColor: mine ? theme.primary : theme.border,
                  },
                ]}>
                <AppText variant="caption">{mine ? 'Sen' : message.senderName}</AppText>
                <AppText>{message.body}</AppText>
                {!mine ? <>
                  <AppButton label="Mesajı şikâyet et" variant="ghost" onPress={() => router.push(`/trust-center?kind=ChatMessage&targetId=${encodeURIComponent(message.messageId)}` as Href)} />
                  <AppButton label="Kullanıcıyı şikâyet et / engelle" variant="ghost" onPress={() => router.push(`/trust-center?kind=User&targetId=${encodeURIComponent(message.senderId)}` as Href)} />
                </> : null}
                <AppText muted variant="caption">
                  {formatDateTime(message.sentAtUtc, conversation?.timeZoneId)}
                </AppText>
              </AppCard>
            </View>
          );
        }}
      />
      <AppCard style={styles.composer}>
        <AppTextField
          label="Mesajın"
          maxLength={2000}
          multiline
          onChangeText={setBody}
          onSubmitEditing={submit}
          placeholder="Bir soru yaz…"
          returnKeyType="send"
          value={body}
        />
        {send.error ? (
          <AppText style={{ color: theme.danger }} variant="caption">
            {send.error instanceof Error ? send.error.message : 'Mesaj gönderilemedi.'}
          </AppText>
        ) : null}
        <AppButton
          disabled={!body.trim()}
          label="Gönder"
          loading={send.isPending}
          onPress={submit}
        />
      </AppCard>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  composer: {
    alignItems: 'flex-end',
    gap: spacing.sm,
    marginBottom: spacing.xs,
    marginTop: spacing.lg,
  },
  message: { borderRadius: radii.md, gap: spacing.xs, maxWidth: 680 },
  messageRow: { alignItems: 'flex-start', marginVertical: spacing.xs },
  messageRowMine: { alignItems: 'flex-end' },
  messages: { flex: 1, marginTop: spacing.md },
  messageContent: { paddingVertical: spacing.sm },
  realtimeRecovery: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
    marginTop: spacing.lg,
  },
  realtimeRecoveryCopy: { flex: 1, gap: spacing.xs, minWidth: 240 },
  topActions: { alignItems: 'center', flexDirection: 'row', gap: spacing.sm },
});
