import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Image } from 'expo-image';
import * as Linking from 'expo-linking';
import { useRouter, type Href } from 'expo-router';
import { useEffect, useState } from 'react';
import { Platform, Share, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { OperationFeedback, opsStyles } from '@/features/operations/components/operation-fields';
import type { PublicBusinessDetail } from '@/services/api/contracts';
import { marketplaceApi, mediaUrl } from '@/services/api/marketplace-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useSessionStore } from '@/services/session/session-store';

import { useMarketplaceLibrary } from '../use-marketplace-library';

import { BusinessMap } from './business-map';

export function ProfileExtras({ detail: d }: { detail: PublicBusinessDetail }) {
  const [map, setMap] = useState(false);
  const scope = useOptionalSessionQueryScope(); const status = useSessionStore(s => s.status);
  const customer = status === 'authenticated' && scope?.mode === 'customer';
  const router = useRouter(); const client = useQueryClient(); const library = useMarketplaceLibrary();
  const favorite = !library.error && !!library.data?.favorites.some(x => x.businessId === d.businessId);
  const save = useMutation({ mutationFn: () => marketplaceApi.favorite(d.businessId, !favorite), onSuccess: async () => {
    if (scope && isCurrentSessionQueryScope(scope)) await client.invalidateQueries({ queryKey: queryKeys.marketplace.library(scope) });
  } });
  const share = useMutation({ mutationFn: async () => {
    const url = Platform.OS === 'web' && typeof window !== 'undefined' ? new URL(`/business/${d.businessId}`, window.location.origin).href : Linking.createURL(`/business/${d.businessId}`);
    if (Platform.OS === 'web' && typeof navigator !== 'undefined') {
      if (navigator.share) await navigator.share({ title: d.businessName, url });
      else if (navigator.clipboard) await navigator.clipboard.writeText(url);
      else throw new Error(`Paylaşılabilir bağlantı: ${url}`);
    } else await Share.share({ message: `${d.businessName} — ${url}`, url });
  } });
  useEffect(() => { if (customer) void marketplaceApi.viewed(d.businessId).then(() => {
    if (scope && isCurrentSessionQueryScope(scope)) void client.invalidateQueries({ queryKey: queryKeys.marketplace.library(scope) });
  }).catch(() => undefined); }, [customer, d.businessId, client, scope]);
  return <View style={opsStyles.stack}>
    {d.media?.filter(x => x.kind === 'cover' || x.kind === 'gallery').map(x => <Image key={x.id} source={mediaUrl(x.url)} accessibilityLabel={x.kind === 'cover' ? `${d.businessName} kapak görseli` : `${d.businessName} galeri fotoğrafı`} contentFit="cover" style={{ width: '100%', height: x.kind === 'cover' ? 260 : 180, borderRadius: 16 }} />)}
    {d.description ? <AppText>{d.description}</AppText> : null}
    {d.amenities?.length ? <AppText muted>Olanaklar: {d.amenities.map(x => ({ wifi: 'Wi-Fi', parking: 'Otopark', accessible: 'Erişilebilir giriş', card: 'Kartla ödeme', waiting: 'Bekleme alanı' })[x] ?? x).join(' · ')}</AppText> : null}
    <View style={opsStyles.row}>
      <AppButton label={favorite ? 'Favorilerimden çıkar' : 'Favorilerime ekle'} selected={favorite} variant="secondary" loading={save.isPending} disabled={customer && (library.isPending || !!library.error)} onPress={() => customer ? save.mutate() : router.push(`${status === 'authenticated' ? '/select-access' : '/sign-in'}?next=${encodeURIComponent(`/business/${d.businessId}`)}` as Href)} />
      <AppButton label="İşletmeyi paylaş" variant="ghost" loading={share.isPending} onPress={() => share.mutate()} />
      <AppButton label="Yol tarifi" variant="ghost" onPress={() => { void Linking.openURL(`https://www.google.com/maps/dir/?api=1&destination=${d.latitude},${d.longitude}`).catch(() => undefined); }} />
      {d.phone ? <AppButton label="Telefon" variant="ghost" onPress={() => { void Linking.openURL(`tel:${d.phone!.replace(/[^+\d]/g, '')}`).catch(() => undefined); }} /> : null}
      {[['Web sitesi', d.websiteUrl], ['Instagram', d.instagramUrl]].map(([label, url]) => url?.startsWith('https://') ? <AppButton key={label} label={label!} variant="ghost" onPress={() => { void Linking.openURL(url).catch(() => undefined); }} /> : null)}
    </View>
    <OperationFeedback error={save.error ?? share.error ?? library.error} />
    {share.isSuccess && Platform.OS === 'web' ? <AppText muted>Bağlantı paylaşıldı veya panoya kopyalandı.</AppText> : null}
    <AppButton label={map ? 'Haritayı kapat' : 'Haritada göster (OpenStreetMap)'} variant="secondary" onPress={() => setMap(!map)} />
    {map ? <><AppText muted>Harita sağlayıcısına bu işletmenin koordinatı gönderilir; cihaz konumun gönderilmez. © OpenStreetMap katkıda bulunanlar.</AppText><BusinessMap latitude={d.latitude} longitude={d.longitude} name={d.businessName} /></> : null}
  </View>;
}
