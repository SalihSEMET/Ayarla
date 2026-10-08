import { useRouter, type Href } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useSessionStore } from '@/services/session/session-store';

export function AccessAccountScreen({ roleLabel, operationsHref }: { roleLabel: string; operationsHref?: Href }) {
  const router = useRouter();
  const theme = useAppTheme();
  const error = useSessionStore((state) => state.error);
  const session = useSessionStore((state) => state.session);
  const signOut = useSessionStore((state) => state.signOut);
  const showAccessSelection = useSessionStore((state) => state.showAccessSelection);

  const switchAccess = async () => {
    await showAccessSelection();
    router.replace('/select-access');
  };

  const logout = async () => {
    await signOut();
    router.replace('/sign-in');
  };

  return (
    <AppScreen contentStyle={styles.content}>
      <AppTopBar eyebrow={roleLabel} title="Hesabım" />
      <View style={styles.hero}>
        <SectionHeading
          description="Aktif işletme erişimini veya oturumunu buradan değiştirebilirsin."
          title="Oturum bilgileri"
        />
      </View>
      <AppCard style={styles.card}>
        <AppText variant="heading">{session?.email}</AppText>
        {operationsHref ? <AppButton label="İşletme operasyonları ve yetkilerim" variant="secondary" onPress={() => router.push(operationsHref)} /> : null}
        <AppButton label="Hesap güvenliği ve cihaz oturumları" variant="secondary" onPress={() => router.push('/account-security' as Href)} />
        <AppButton label="Güven merkezi, davetler ve itirazlar" variant="secondary" onPress={() => router.push('/trust-center' as Href)} />
        <AppText muted variant="caption">
          {roleLabel}
        </AppText>
        {session?.tenantId ? (
          <AppText muted variant="caption">
            İşletme erişimi: {session.tenantId}
          </AppText>
        ) : null}
        {session?.tenants.length ? (
          <AppButton
            fullWidth
            label="Erişimi değiştir"
            onPress={() => void switchAccess().catch(() => undefined)}
            variant="secondary"
          />
        ) : null}
        {error ? (
          <AppText
            accessibilityLiveRegion="assertive"
            accessibilityRole="alert"
            style={{ color: theme.danger }}
            variant="caption">
            {error}
          </AppText>
        ) : null}
        <AppButton
          fullWidth
          label="Çıkış yap"
          onPress={() => void logout().catch(() => undefined)}
          variant="ghost"
        />
      </AppCard>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.md },
  content: { maxWidth: 720 },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
});
