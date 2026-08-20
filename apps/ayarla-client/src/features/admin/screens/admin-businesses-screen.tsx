import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { adminApi } from '@/services/api/admin-api';
import { ApiError } from '@/services/api/api-client';
import { SubscriptionPlan } from '@/services/api/contracts';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

const planLabels = {
  [SubscriptionPlan.Basic]: 'Basic',
  [SubscriptionPlan.Pro]: 'Pro',
  [SubscriptionPlan.Enterprise]: 'Enterprise',
};

export function AdminBusinessesScreen() {
  const [search, setSearch] = useState('');
  const businesses = useQuery({
    queryFn: adminApi.getBusinesses,
    queryKey: ['admin', 'businesses'],
  });
  const normalizedSearch = search.trim().toLocaleLowerCase('tr-TR');
  const visibleBusinesses = businesses.data?.filter((business) =>
    [
      business.businessName,
      business.category,
      business.city,
      business.district,
      business.ownerEmail,
    ].some((value) => value.toLocaleLowerCase('tr-TR').includes(normalizedSearch)),
  );

  return (
    <AppScreen>
      <AppTopBar eyebrow="Super Admin" title="İşletmeler" />
      <View style={styles.hero}>
        <SectionHeading
          description="Self-service kayıt olan işletmeleri ve operasyon hacimlerini salt okunur olarak gözlemle."
          title="Platform kataloğu"
        />
        <View style={styles.searchField}>
          <AppTextField
            label="İşletme ara"
            onChangeText={setSearch}
            placeholder="Ad, kategori, şehir veya e-posta"
            value={search}
          />
        </View>
      </View>
      {businesses.isPending ? <LoadingState label="İşletmeler yükleniyor…" /> : null}
      {businesses.isError ? (
        <ErrorState
          message={businesses.error instanceof ApiError ? businesses.error.message : undefined}
          onRetry={() => void businesses.refetch()}
        />
      ) : null}
      {visibleBusinesses?.length === 0 ? (
        <EmptyState
          description="Arama metnini temizle veya farklı bir ifade dene."
          title="Eşleşen işletme yok"
        />
      ) : null}
      <View style={styles.list}>
        {visibleBusinesses?.map((business) => (
          <AppCard key={business.businessId} style={styles.card}>
            <View style={styles.heading}>
              <View style={styles.grow}>
                <AppText variant="heading">{business.businessName}</AppText>
                <AppText muted variant="caption">
                  {business.category} · {business.district}, {business.city}
                </AppText>
              </View>
              <StatusPill
                label={planLabels[business.subscriptionPlan]}
                tone={
                  business.subscriptionPlan === SubscriptionPlan.Basic ? 'neutral' : 'success'
                }
              />
            </View>
            <AppText>{business.ownerEmail}</AppText>
            <View style={styles.metrics}>
              <AppText muted variant="caption">
                {business.employeeCount} çalışan
              </AppText>
              <AppText muted variant="caption">
                {business.appointmentCount} randevu
              </AppText>
              <AppText muted variant="caption">
                {formatCurrency(business.completedRevenue)} tamamlanan hacim
              </AppText>
            </View>
            <AppText muted variant="caption">
              Kayıt: {formatDateTime(business.createdAtUtc)}
            </AppText>
          </AppCard>
        ))}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 220 },
  heading: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  hero: { gap: spacing.lg, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  list: { gap: spacing.md },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  searchField: { maxWidth: 520 },
});
