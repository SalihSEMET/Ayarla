import { Redirect, useRouter, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { spacing } from '@/constants/theme';
import { marketplaceReturn } from '@/features/marketplace/navigation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';

const roleLabels = {
  BusinessOwner: 'İşletme yöneticisi',
  Customer: 'Müşteri',
  Employee: 'Çalışan',
  SuperAdmin: 'Platform yöneticisi',
} as const;

export function AccessSelectionScreen() {
  const router = useRouter();
  const { next } = useLocalSearchParams<{ next?: string }>();
  const theme = useAppTheme();
  const [selectedTenantId, setSelectedTenantId] = useState<string | null>(null);
  const session = useSessionStore((state) => state.session);
  const error = useSessionStore((state) => state.error);
  const selectTenant = useSessionStore((state) => state.selectTenant);
  const continueAsCustomer = useSessionStore((state) => state.continueAsCustomer);

  if (!session) {
    return <Redirect href="/sign-in" />;
  }

  const chooseTenant = async (tenantId: string) => {
    setSelectedTenantId(tenantId);
    try {
      await selectTenant(tenantId);
      router.replace(getSessionHome(useSessionStore.getState().mode));
    } catch {
      setSelectedTenantId(null);
    }
  };

  const chooseCustomer = async () => {
    await continueAsCustomer();
    router.replace(marketplaceReturn(next) ?? '/customer');
  };

  return (
    <AuthShell
      backHref="/discover"
      description="Bu oturumda kullanmak istediğin çalışma alanını seç. Daha sonra tekrar değiştirebilirsin."
      title="Nasıl devam edeceksin?">
      <AppButton
        fullWidth
        label="Müşteri olarak devam et"
        onPress={() => void chooseCustomer().catch(() => undefined)}
        variant="secondary"
      />
      <View style={styles.dividerRow}>
        <View style={[styles.divider, { backgroundColor: theme.border }]} />
        <AppText muted variant="caption">
          İŞLETME ERİŞİMLERİN
        </AppText>
        <View style={[styles.divider, { backgroundColor: theme.border }]} />
      </View>
      {session.tenants.map((tenant) => (
        <AppCard key={tenant.tenantId} style={styles.tenantCard}>
          <View style={styles.tenantCopy}>
            <AppText variant="bodyStrong">{tenant.tenantName}</AppText>
            <AppText muted variant="caption">
              {tenant.roles.map((role) => roleLabels[role]).join(' · ')}
            </AppText>
          </View>
          <AppButton
            label="Seç"
            loading={selectedTenantId === tenant.tenantId}
            onPress={() => void chooseTenant(tenant.tenantId)}
            variant="ghost"
          />
        </AppCard>
      ))}
      <FormError message={error} />
    </AuthShell>
  );
}

const styles = StyleSheet.create({
  divider: {
    flex: 1,
    height: 1,
  },
  dividerRow: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  tenantCard: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  tenantCopy: {
    flex: 1,
    gap: spacing.xxs,
  },
});
