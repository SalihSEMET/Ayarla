import { useQuery } from '@tanstack/react-query';
import { type Href, Redirect, useRouter } from 'expo-router';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { spacing } from '@/constants/theme';
import { apiRequest } from '@/services/api/api-client';
import { isolatedDemoEnabled, useDemoVisitStore } from '@/services/demo/demo-visit';

type DemoMessage = { id: string; createdAt: string; message: { recipient: string; subject: string; body: string } | null };
export default function DemoMailboxRoute() {
  return isolatedDemoEnabled ? <Mailbox /> : <Redirect href="/" />;
}

function Mailbox() {
  const router = useRouter();
  const expires = useDemoVisitStore(state => state.visit?.expiresAtUtc);
  const inbox = useQuery({ queryKey: ['demo-mailbox', expires],
    queryFn: ({ signal }) => apiRequest<DemoMessage[]>('/api/demo/mailbox', { signal }), refetchInterval: 10_000 });
  return (
    <AppScreen contentStyle={{ gap: spacing.md }}>
      <AppTopBar title="Demo e-posta kutusu" eyebrow="Yalnız bu ziyaret" backHref="/" />
      <AppText muted>E-posta doğrulama bağlantılarını ve şifre sıfırlama kodlarını burada görebilirsin. Gerçek bir adrese gönderim yapılmaz. Süresi dolan iletiler listelenmez.</AppText>
      <AppButton label="İletileri yenile" loading={inbox.isFetching} onPress={() => { void inbox.refetch(); }} variant="secondary" />
      {inbox.isError ? <AppText accessibilityRole="alert">{inbox.error.message}</AppText> : null}
      {inbox.data?.length === 0 ? <AppText muted>Henüz ileti yok. Doğrulama veya şifre sıfırlama isteği yaptıktan sonra burayı aç.</AppText> : null}
      {inbox.data?.map(item => item.message ? (
        <AppCard key={item.id} style={{ gap: spacing.sm }}>
          <AppText variant="bodyStrong">{item.message.subject}</AppText>
          <AppText muted variant="caption">{item.message.recipient}</AppText>
          <AppText selectable>{item.message.body}</AppText>
          <View style={{ gap: spacing.sm }}>
            {localActions(item.message.body).map(href => <AppButton key={href} label="İşlemi bu ziyarette aç" variant="secondary" onPress={() => router.push(href as Href)} />)}
          </View>
        </AppCard>
      ) : null)}
    </AppScreen>
  );
}

function localActions(body: string): string[] {
  // Never render arbitrary HTML or open a mail-body URL in another origin/tab.
  return [...new Set((body.match(/https?:\/\/[^\s]+/g) ?? []).flatMap(value => {
    try {
      const url = new URL(value);
      return ['/account-link', '/trust-center', '/sign-in'].includes(url.pathname) ? [`${url.pathname}${url.search}`] : [];
    } catch { return []; }
  }))];
}
