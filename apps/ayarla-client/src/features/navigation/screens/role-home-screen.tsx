import { useRouter } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { BrandMark } from '@/components/ui/brand-mark';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useSessionStore } from '@/services/session/session-store';

type RoleHomeScreenProps = {
  description: string;
  roleLabel: string;
  title: string;
};

export function RoleHomeScreen({ description, roleLabel, title }: RoleHomeScreenProps) {
  const router = useRouter();
  const theme = useAppTheme();
  const error = useSessionStore((state) => state.error);
  const session = useSessionStore((state) => state.session);
  const signOut = useSessionStore((state) => state.signOut);
  const showAccessSelection = useSessionStore((state) => state.showAccessSelection);

  const changeAccess = async () => {
    await showAccessSelection();
    router.replace('/select-access');
  };

  const logout = async () => {
    await signOut();
    router.replace('/');
  };

  return (
    <AppScreen>
      <View style={styles.header}>
        <BrandMark />
        <StatusPill label={roleLabel} />
      </View>
      <View style={styles.hero}>
        <AppText variant="title">{title}</AppText>
        <AppText muted style={styles.description}>
          {description}
        </AppText>
      </View>
      <AppCard style={styles.sessionCard}>
        <View style={styles.sessionCopy}>
          <AppText variant="bodyStrong">Aktif oturum</AppText>
          <AppText muted>{session?.email}</AppText>
          {session?.tenantId ? (
            <AppText muted variant="caption">
              Tenant: {session.tenantId}
            </AppText>
          ) : null}
        </View>
        <View style={styles.actions}>
          {session?.tenants.length ? (
            <AppButton
              label="Erişimi değiştir"
              onPress={() => void changeAccess().catch(() => undefined)}
              variant="secondary"
            />
          ) : null}
          <AppButton
            label="Çıkış yap"
            onPress={() => void logout().catch(() => undefined)}
            variant="ghost"
          />
        </View>
        {error ? (
          <AppText
            accessibilityLiveRegion="assertive"
            accessibilityRole="alert"
            style={{ color: theme.danger }}
            variant="caption">
            {error}
          </AppText>
        ) : null}
      </AppCard>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  actions: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  description: {
    maxWidth: 680,
  },
  header: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  hero: {
    gap: spacing.sm,
    marginVertical: spacing.xxl,
  },
  sessionCard: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.lg,
    justifyContent: 'space-between',
  },
  sessionCopy: {
    gap: spacing.xxs,
  },
});
