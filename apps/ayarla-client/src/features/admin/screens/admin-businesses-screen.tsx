import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { CursorPageControls } from '@/components/ui/cursor-page-controls';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { adminApi } from '@/services/api/admin-api';
import { ApiError } from '@/services/api/api-client';
import type { PlatformBusiness } from '@/services/api/contracts';
import { trustApi } from '@/services/api/trust-api';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';
import { useCursorList } from '@/services/query/use-cursor-list';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

export function AdminBusinessesScreen() {
  const queryScope = useSessionQueryScope();
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const businesses = useCursorList({
    queryFn: (cursor, signal) => adminApi.getBusinessesPage(cursor, appliedSearch, signal),
    queryKey: [...queryKeys.admin.businesses(queryScope), appliedSearch],
  });
  const visibleBusinesses = businesses.data;

  return (
    <AppScreen>
      <AppTopBar eyebrow="Super Admin" title="İşletmeler" />
      <View style={styles.hero}>
        <SectionHeading
          description="Başvuruları GPS dışında bağımsız kanıtla değerlendir. Karar ve gerekçe denetim kaydına eklenir."
          title="Platform kataloğu"
        />
        <View style={styles.searchField}>
          <AppTextField
            label="İşletme ara"
            onChangeText={setSearch}
            placeholder="Ad, kategori, şehir veya e-posta"
            maxLength={200}
            value={search}
          />
          <AppButton label="Ara" onPress={() => setAppliedSearch(search.trim())} />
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
            <View style={styles.grow}>
              <AppText variant="heading">{business.businessName}</AppText>
              <AppText muted variant="caption">
                {business.category} · {business.district}, {business.city}
              </AppText>
            </View>
            <AppText>{business.ownerEmail}</AppText>
            <AppText>Durum: {business.verificationStatus}</AppText>
            <AppText muted>{business.address}</AppText>
            <AppText muted>E-posta doğrulandı: {business.ownerEmailVerified ? 'Evet' : 'Hayır'} · Konum sinyali: {business.hasLocationProof ? 'Var (kimlik kanıtı değildir)' : 'Eski kayıt / yok'}</AppText>
            {business.verificationReason ? <AppText>Gerekçe: {business.verificationReason}</AppText> : null}
            {business.verificationEvidence ? <AppText>Kanıt: {business.verificationEvidence}</AppText> : null}
            {business.verificationAppeal ? <AppText>İtiraz: {business.verificationAppeal}</AppText> : null}
            <BusinessDecisionForm key={`${business.businessId}:${business.verificationStatus}:${business.verificationAppeal}`} business={business} scope={queryScope} />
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
      <CursorPageControls list={businesses} />
    </AppScreen>
  );
}

function BusinessDecisionForm({ business, scope }: { business: PlatformBusiness; scope: SessionQueryScope }) {
  const client = useQueryClient();
  const [reason, setReason] = useState('');
  const [evidence, setEvidence] = useState('');
  const mutation = useMutation({ mutationFn: (status: string) => trustApi.decideBusiness(business.businessId, status, reason.trim(), evidence.trim()),
    onSuccess: async () => { if (isCurrentSessionQueryScope(scope)) await client.invalidateQueries({ queryKey: queryKeys.admin.all(scope) }); } });
  const valid = reason.trim().length >= 5 && reason.trim().length <= 1000;
  return <View style={styles.card}>
    <AppTextField label="Karar gerekçesi" value={reason} onChangeText={setReason} maxLength={1000} multiline />
    <AppTextField label="Bağımsız doğrulama kanıtı / kayıt referansı" value={evidence} onChangeText={setEvidence} maxLength={1000} multiline />
    <AppButton label="Onayla ve yayına aç" disabled={!valid || evidence.trim().length < 5} loading={mutation.isPending} onPress={() => mutation.mutate('Verified')} />
    <AppButton label="Başvuruyu reddet" variant="secondary" disabled={!valid} loading={mutation.isPending} onPress={() => mutation.mutate('Rejected')} />
    <AppButton label="İşletmeyi askıya al" variant="ghost" disabled={!valid} loading={mutation.isPending} onPress={() => mutation.mutate('Suspended')} />
    {mutation.isError ? <ErrorState message={mutation.error instanceof Error ? mutation.error.message : undefined} /> : null}
  </View>;
}

const styles = StyleSheet.create({
  card: { gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 220 },
  hero: { gap: spacing.lg, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  list: { gap: spacing.md },
  metrics: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  searchField: { maxWidth: 520 },
});
