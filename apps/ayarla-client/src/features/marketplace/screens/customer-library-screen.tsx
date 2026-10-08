import { useRouter, type Href } from 'expo-router';
import { useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { BusinessCard } from '@/features/customer/components/business-card';
import { OperationFeedback, opsStyles } from '@/features/operations/components/operation-fields';
import { useOperationMutation } from '@/features/operations/use-operations';
import { marketplaceApi } from '@/services/api/marketplace-api';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';

import { useMarketplaceLibrary } from '../use-marketplace-library';

function LibraryContent() {
  const library = useMarketplaceLibrary(); const router = useRouter();
  const [confirm, setConfirm] = useState('');
  const remove = useOperationMutation((id: string) => marketplaceApi.deleteSearch(id), () => setConfirm(''));
  const cancel = useOperationMutation((id: string) => marketplaceApi.cancelWaitlist(id));
  const unfavorite = useOperationMutation((id: string) => marketplaceApi.favorite(id, false));
  return <AppScreen contentStyle={{ gap: 24 }}>
    <AppTopBar eyebrow="Müşteri" title="Koleksiyonum" actions={<AppButton label="Keşfet" variant="ghost" onPress={() => router.push('/discover' as Href)} />} />
    <OperationFeedback error={remove.error ?? cancel.error ?? unfavorite.error} />
    {library.isPending ? <LoadingState label="Koleksiyonun yükleniyor…" /> : library.error ? <ErrorState message={library.error.message} onRetry={() => void library.refetch()} /> : <>
      <AppText variant="heading">Favorilerim</AppText>
      {!library.data?.favorites.length ? <AppText muted>Henüz favori işletmen yok.</AppText> : null}
      {library.data?.favorites.map(b => <View key={b.businessId} style={opsStyles.stack}><BusinessCard business={b} showOpeningStatus={false} onPress={() => router.push(`/business/${b.businessId}` as Href)} /><AppButton label="Favorilerimden çıkar" variant="ghost" loading={unfavorite.isPending} onPress={() => unfavorite.mutate(b.businessId)} /></View>)}
      <AppText variant="heading">Son görüntülenenler</AppText>
      <AppText muted>En son 30 işletme gösterilir. Yayından kaldırılan işletmeler listelenmez.</AppText>
      {library.data?.recent.map(b => <BusinessCard key={b.businessId} business={b} showOpeningStatus={false} onPress={() => router.push(`/business/${b.businessId}` as Href)} />)}
      <AppText variant="heading">Kayıtlı aramalar</AppText>
      {!library.data?.searches.length ? <AppText muted>Keşfet ekranından bir arama kaydedebilirsin. Cihaz konumun kaydedilmez.</AppText> : null}
      {library.data?.searches.map(s => <AppCard key={s.id} style={opsStyles.stack}><AppText variant="bodyStrong">{s.name}</AppText><View style={opsStyles.row}><AppButton label="Aramayı aç" variant="secondary" onPress={() => router.push(`/discover?filters=${encodeURIComponent(JSON.stringify(s.filters))}` as Href)} />{confirm === s.id ? <><AppButton label="Silme işlemini onayla" variant="danger" loading={remove.isPending} onPress={() => remove.mutate(s.id)} /><AppButton label="Vazgeç" variant="ghost" onPress={() => setConfirm('')} /></> : <AppButton label="Sil" variant="ghost" onPress={() => setConfirm(s.id)} />}</View></AppCard>)}
      <AppText variant="heading">Uygunluk bildirimleri</AppText>
      <AppText muted>Bir saat boşalınca tek seferlik uygulama içi bildirim gelir; desteklenen cihazda randevu bildirimleri açıksa push da gönderilir. Bu liste yer ayırmaz ve randevu oluşturmaz.</AppText>
      {!library.data?.waitlist.length ? <AppText muted>Aktif bekleme isteğin yok.</AppText> : null}
      {library.data?.waitlist.map(w => <AppCard key={w.id} style={opsStyles.stack}><AppText variant="bodyStrong">{w.businessName} · {w.serviceName}</AppText><AppText>{w.date} · {w.status === 2 ? 'Uygunluk bildirimi gönderildi' : 'Uygun saat bekleniyor'}</AppText><View style={opsStyles.row}><AppButton label="Saatleri kontrol et" variant="secondary" onPress={() => router.push(`/customer/business/${w.businessId}/book?employeeId=${w.employeeId}&serviceId=${w.serviceId}&date=${w.date}` as Href)} /><AppButton label="Bekleme isteğini kaldır" variant="ghost" loading={cancel.isPending} onPress={() => cancel.mutate(w.id)} /></View></AppCard>)}
    </>}
  </AppScreen>;
}
export function CustomerLibraryScreen() {
  const scope = useSessionQueryScope();
  return <LibraryContent key={JSON.stringify(scope)} />;
}
