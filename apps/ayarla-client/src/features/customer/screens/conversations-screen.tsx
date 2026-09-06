import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { ApiError } from '@/services/api/api-client';
import { customerApi } from '@/services/api/customer-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';

type ConversationsScreenProps = {
  audience?: 'customer' | 'employee' | 'owner';
};

export function ConversationsScreen({ audience = 'customer' }: ConversationsScreenProps) {
  const router = useRouter();
  const queryScope = useSessionQueryScope();
  const conversations = useQuery({
    queryFn: ({ signal }) => customerApi.getConversations(signal),
    queryKey: queryKeys.chat.conversations(queryScope),
  });

  return (
    <AppScreen>
      <AppTopBar eyebrow={audience === 'customer' ? 'Müşteri' : 'İşletme'} title="Mesajlar" />
      <View style={styles.hero}>
        <SectionHeading
          description={
            audience === 'customer'
              ? 'Randevu öncesi sorularını doğrudan işletmeye ilet.'
              : 'Müşterilerinle işletme adına güvenli şekilde mesajlaş.'
          }
          title="Konuşmaların"
        />
      </View>
      {conversations.isPending ? <LoadingState label="Konuşmalar yükleniyor…" /> : null}
      {conversations.isError ? (
        <ErrorState
          message={
            conversations.error instanceof ApiError
              ? conversations.error.message
              : undefined
          }
          onRetry={() => void conversations.refetch()}
        />
      ) : null}
      {conversations.data?.length === 0 ? (
        <EmptyState
          actionLabel={audience === 'customer' ? 'İşletme keşfet' : undefined}
          description={
            audience === 'customer'
              ? 'Bir işletmenin sayfasından konuşma başlatabilirsin.'
              : 'Bir müşteri işletmeyle konuşma başlattığında burada görünecek.'
          }
          onAction={audience === 'customer' ? () => router.push('/customer') : undefined}
          title="Henüz konuşman yok"
        />
      ) : null}
      <View style={styles.list}>
        {conversations.data?.map((conversation) => (
          <Pressable
            accessibilityLabel={`${conversation.businessName} konuşmasını aç`}
            accessibilityRole="button"
            key={conversation.conversationId}
            onPress={() =>
              router.push({
                pathname:
                  audience === 'customer'
                    ? '/customer/messages/[conversationId]'
                    : audience === 'owner'
                      ? '/owner/messages/[conversationId]'
                      : '/employee/messages/[conversationId]',
                params: { conversationId: conversation.conversationId },
              })
            }
            style={({ pressed }) => pressed && styles.pressed}>
            <AppCard style={styles.conversation}>
              <View style={styles.grow}>
                <AppText variant="heading">{conversation.businessName}</AppText>
                <AppText muted variant="caption">
                  {conversation.lastMessageAtUtc
                    ? `Son mesaj: ${formatDateTime(conversation.lastMessageAtUtc)}`
                    : 'Yeni konuşma'}
                </AppText>
              </View>
              <AppText variant="heading">›</AppText>
            </AppCard>
          </Pressable>
        ))}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  conversation: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.md,
  },
  grow: { flex: 1, gap: spacing.xxs },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  list: { gap: spacing.md },
  pressed: { opacity: 0.78 },
});
