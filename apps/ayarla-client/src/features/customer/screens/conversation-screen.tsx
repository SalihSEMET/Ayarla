import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { randomUUID } from 'expo-crypto';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';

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
import { useChatRealtime } from '@/services/realtime/use-chat-realtime';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';

export function ConversationScreen() {
  const { conversationId } = useLocalSearchParams<{ conversationId: string }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const userId = useSessionStore((state) => state.session?.userId);
  const [body, setBody] = useState('');
  const realtime = useChatRealtime(conversationId);
  const conversations = useQuery({
    queryFn: ({ signal }) => customerApi.getConversations(signal),
    queryKey: queryKeys.chat.conversations(queryScope),
  });
  const messages = useQuery({
    enabled: Boolean(conversationId),
    queryFn: ({ signal }) =>
      customerApi.getMessages(conversationId, undefined, signal),
    queryKey: queryKeys.chat.messages(queryScope, conversationId),
    refetchInterval: realtime.connected ? false : 10_000,
  });
  useEffect(() => {
    if (!conversationId || !messages.data || !isCurrentSessionQueryScope(queryScope)) return;
    const controller = new AbortController();
    void notificationInboxApi.readConversation(conversationId, controller.signal).then(() => {
      if (isCurrentSessionQueryScope(queryScope)) void queryClient.invalidateQueries({ queryKey: queryKeys.inbox.all(queryScope) });
    }).catch(() => undefined);
    return () => controller.abort();
  }, [conversationId, messages.data, queryClient, queryScope]);
  const send = useMutation({
    mutationFn: async (messageBody: string) => {
      const clientMessageId = randomUUID();
      const sentRealtime = await realtime.sendMessage(clientMessageId, messageBody);
      return sentRealtime
        ? null
        : customerApi.sendMessage(conversationId, clientMessageId, messageBody);
    },
    onSuccess: (message) => {
      if (message) {
        queryClient.setQueryData<ChatMessage[]>(
          queryKeys.chat.messages(queryScope, conversationId),
          (current = []) =>
            current.some((item) => item.messageId === message.messageId)
              ? current
              : [...current, message],
        );
      }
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
    <AppScreen>
      <AppTopBar
        actions={
          <View style={styles.topActions}>
            <StatusPill
              label={realtime.status.label}
              tone={realtime.status.tone}
            />
            <AppButton label="Geri" onPress={() => router.back()} variant="ghost" />
          </View>
        }
        eyebrow="Mesajlar"
        title={conversation?.businessName ?? 'Konuşma'}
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
      <View style={styles.messages}>
        {messages.isPending ? <LoadingState label="Mesajlar yükleniyor…" /> : null}
        {messages.isError ? (
          <ErrorState
            message={messages.error instanceof ApiError ? messages.error.message : undefined}
            onRetry={() => void messages.refetch()}
          />
        ) : null}
        {messages.data?.length === 0 ? (
          <EmptyState
            description="Sorunu yazdığında işletme bu konuşmadan yanıtlayabilir."
            title="İlk mesajı sen gönder"
          />
        ) : null}
        {messages.data?.map((message) => {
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
                <AppText muted variant="caption">
                  {formatDateTime(message.sentAtUtc)}
                </AppText>
              </AppCard>
            </View>
          );
        })}
      </View>
      <AppCard style={styles.composer}>
        <AppTextField
          label="Mesajın"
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
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
    marginBottom: spacing.xl,
    marginTop: spacing.lg,
  },
  message: { borderRadius: radii.md, gap: spacing.xs, maxWidth: 680 },
  messageRow: { alignItems: 'flex-start' },
  messageRowMine: { alignItems: 'flex-end' },
  messages: { gap: spacing.sm, paddingTop: spacing.xxl },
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
