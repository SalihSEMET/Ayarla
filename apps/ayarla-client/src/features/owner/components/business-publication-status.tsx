import { useQuery } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { StatusPill } from '@/components/ui/status-pill';
import { spacing } from '@/constants/theme';
import { trustApi } from '@/services/api/trust-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';

const statusLabels: Record<string, string> = {
  PendingVerification: 'Yönetici onayı bekliyor', Verified: 'Keşfet’te yayında',
  Rejected: 'Başvuru reddedildi', Suspended: 'Yayın askıya alındı',
};

export function BusinessPublicationStatus() {
  const scope = useSessionQueryScope();
  const router = useRouter();
  const business = useQuery({ queryKey: queryKeys.trust.business(scope),
    queryFn: ({ signal }) => trustApi.business(signal), staleTime: 0 });
  const published = business.data?.status === 'Verified';
  return <AppCard style={{ gap: spacing.md }}>
    <View><AppText variant="heading">Keşfet yayın durumu</AppText></View>
    {business.isPending ? <LoadingState label="Yayın durumu yükleniyor…" /> : null}
    {business.error ? <ErrorState message={business.error.message} onRetry={() => void business.refetch()} /> : null}
    {business.data ? <>
      <StatusPill label={statusLabels[business.data.status] ?? business.data.status} tone={published ? 'success' : 'warning'} />
      <AppText>{published
        ? 'İşletmen Keşfet’te listelenebilir. Çalışma saatleri ve müşteri filtreleri sonuçları etkiler.'
        : 'İşletmen henüz Keşfet’te görünmez. Çalışma saatlerini 24 saat olarak kaydetmek yayın onayı vermez; platform yöneticisinin işletme onayını tamamlaması gerekir.'}</AppText>
      {business.data.reason ? <AppText muted>{business.data.reason}</AppText> : null}
      <AppButton label="Yayın durumunu ve başvuruyu incele" variant="secondary" onPress={() => router.push('/trust-center')} />
    </> : null}
  </AppCard>;
}
