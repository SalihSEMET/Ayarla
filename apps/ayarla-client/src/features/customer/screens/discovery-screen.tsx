import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter, type Href } from 'expo-router';
import { useEffect, useRef, useState } from 'react';
import { View, useWindowDimensions } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppSelectField } from '@/components/ui/app-select-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { BusinessMap } from '@/features/marketplace/components/business-map';
import { OperationFeedback, opsStyles, Toggle } from '@/features/operations/components/operation-fields';
import { type BusinessSearchRequest } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { marketplaceApi } from '@/services/api/marketplace-api';
import { getBusinessDeviceLocation } from '@/services/location/business-device-location';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useOptionalSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

import { BusinessCard } from '../components/business-card';

function readFilters(value: unknown): BusinessSearchRequest {
  try {
    if (typeof value !== 'string' || value.length > 2000) return {};
    const x = JSON.parse(value);
    if (!x || typeof x !== 'object') return {};
    return { search: typeof x.search === 'string' ? x.search.slice(0, 200) : undefined,
      categoryId: typeof x.categoryId === 'string' ? x.categoryId.slice(0, 40) : undefined,
      city: typeof x.city === 'string' ? x.city.slice(0, 100) : undefined, district: typeof x.district === 'string' ? x.district.slice(0, 100) : undefined,
      minimumRating: [0, 3, 4, 4.5].includes(x.minimumRating) ? x.minimumRating : undefined,
      sort: [1, 3, 4].includes(x.sort) ? x.sort : 1, openNow: !!x.openNow && !!x.city };
  } catch { return {}; }
}
function DiscoveryContent({ favoritesOnly = false }: { favoritesOnly?: boolean }) {
  const { filters: saved } = useLocalSearchParams<{ filters?: string }>();
  const initial = favoritesOnly ? {} : readFilters(saved); const router = useRouter(); const scope = useOptionalSessionQueryScope();
  const epoch = useSessionStore(s => s.sessionEpoch); const { width } = useWindowDimensions(); const client = useQueryClient();
  const [search, setSearch] = useState(initial.search ?? ''), [category, setCategory] = useState(initial.categoryId ?? '');
  const [city, setCity] = useState(initial.city ?? ''), [district, setDistrict] = useState(initial.district ?? '');
  const [rating, setRating] = useState(initial.minimumRating ?? 0), [sort, setSort] = useState<number>(initial.sort ?? 1);
  const [open, setOpen] = useState(initial.openNow ?? false), [page, setPage] = useState(1);
  const [coordinates, setCoordinates] = useState<{ latitude: number; longitude: number } | null>(null);
  const [radius, setRadius] = useState(25);
  const [locating, setLocating] = useState(false), [locationError, setLocationError] = useState<string | null>(null);
  const locationRequest = useRef<AbortController | null>(null);
  useEffect(() => () => locationRequest.current?.abort(), []);
  const [map, setMap] = useState(false), [mapId, setMapId] = useState(''), [searchName, setSearchName] = useState('');
  const request: BusinessSearchRequest = { search: search.trim(), categoryId: category || undefined, city: city.trim(), district: district.trim(), minimumRating: rating || undefined,
    sort, page, pageSize: 12, openNow: open && (!!coordinates || !!city.trim()), latitude: coordinates?.latitude, longitude: coordinates?.longitude, radiusKilometers: coordinates ? radius : undefined };
  const [applied, setApplied] = useState<BusinessSearchRequest>(request);
  const catalog = useQuery({ queryKey: ['public', 'catalog'], queryFn: ({ signal }) => marketplaceApi.catalog(signal), staleTime: 3600000 });
  const businesses = useQuery({
    queryKey: favoritesOnly
      ? (scope ? queryKeys.marketplace.favorites(scope, { ...applied, page }) : ['session', 'unavailable', 'marketplace', 'favorites'])
      : ['public', 'discovery', epoch, applied, page],
    queryFn: ({ signal }) => favoritesOnly ? marketplaceApi.favorites({ ...applied, page }, signal) : customerApi.searchBusinesses({ ...applied, page }, signal),
    enabled: !favoritesOnly || scope?.mode === 'customer',
    staleTime: 0,
    refetchOnMount: 'always',
    placeholderData: keepPreviousData,
  });
  // Removing the last result on a page should return to the last remaining page.
  if (favoritesOnly && businesses.data && !businesses.isPlaceholderData && !businesses.isFetching &&
      page > Math.max(1, businesses.data.totalPages)) {
    setPage(Math.max(1, businesses.data.totalPages));
  }
  const unfavorite = useMutation({ mutationFn: (id: string) => {
    if (!scope || scope.mode !== 'customer' || !isCurrentSessionQueryScope(scope)) throw new Error('Çalışma alanı değişti. İşlemi yeniden başlat.');
    return marketplaceApi.favorite(id, false);
  }, onSuccess: async () => {
    if (scope && isCurrentSessionQueryScope(scope)) await client.invalidateQueries({ queryKey: queryKeys.marketplace.all(scope) });
  } });
  const save = useMutation({ mutationFn: () => marketplaceApi.saveSearch(searchName.trim(), applied), onSuccess: async () => {
    if (scope && isCurrentSessionQueryScope(scope)) await client.invalidateQueries({ queryKey: queryKeys.marketplace.library(scope) });
  } });
  const locate = async () => {
    const controller = new AbortController(); locationRequest.current?.abort(); locationRequest.current = controller;
    setLocating(true); setLocationError(null);
    try {
      const position = await getBusinessDeviceLocation(controller.signal);
      if (!controller.signal.aborted) setCoordinates({ latitude: position.latitude, longitude: position.longitude });
    } catch (e) { if (!controller.signal.aborted) setLocationError(`${e instanceof Error ? e.message : 'Konum alınamadı.'} Şehir/ilçe ile devam edebilirsin.`); }
    finally { if (!controller.signal.aborted) setLocating(false); }
  };
  const rows = businesses.data?.items ?? [];
  const clearFilters = () => {
    locationRequest.current?.abort(); setLocating(false); setLocationError(null);
    setSearch(''); setCategory(''); setCity(''); setDistrict(''); setRating(0); setSort(1); setOpen(false);
    setCoordinates(null); setRadius(25); setPage(1); setMapId(''); setApplied({ sort: 1, page: 1, pageSize: 12 });
  };
  const selected = rows.find(x => x.businessId === mapId) ?? rows[0];
  return <AppScreen contentStyle={{ maxWidth: 1280, gap: 24 }}>
    <AppTopBar eyebrow={favoritesOnly ? 'Müşteri' : 'Ayarla · Keşfet'} title={favoritesOnly ? 'Favorilerim' : 'Kendine zaman ayır.'} actions={favoritesOnly ? undefined : <AppButton label={scope ? 'Panelim' : 'Giriş yap'} variant="ghost" onPress={() => router.push(scope ? getSessionHome(scope.mode) : '/sign-in')} />} />
    <AppText muted>{favoritesOnly ? 'Favori işletmelerini kategori, konum, puan ve çalışma saatlerine göre filtrele. Yalnız yayındaki işletmeler gösterilir.' : 'Yalnız platform tarafından onaylanmış, yayındaki işletmeler gösterilir. Randevu, canlı sıra ve kişisel listeler için müşteri hesabınla devam et.'}</AppText>
    <AppCard style={opsStyles.stack}>
      <AppText variant="heading">{favoritesOnly ? 'Favorilerinde ara' : 'Bugün ne ayarlamak istersin?'}</AppText>
      <AppTextField label="İşletme, kategori veya mahalle ara" maxLength={200} value={search} onChangeText={setSearch} returnKeyType="search" onSubmitEditing={() => { setApplied(request); setPage(1); }} />
      {catalog.error ? <ErrorState message={catalog.error.message} onRetry={() => void catalog.refetch()} /> : null}
      <View style={opsStyles.row}>
        <View style={opsStyles.grow}><AppSelectField label="Kategori" placeholder="Tüm kategoriler" value={(catalog.data?.categories.findIndex(x => x.id === category) ?? -1) + 1} options={[{ value: 0, label: 'Tüm kategoriler' }, ...(catalog.data?.categories ?? []).map((x, i) => ({ value: i + 1, label: x.label }))]} onChange={v => setCategory(catalog.data?.categories[v - 1]?.id ?? '')} /></View>
        <View style={opsStyles.grow}><AppTextField label="Şehir" maxLength={100} placeholder="Örn. Giresun" value={city} onChangeText={v => { setCity(v); setDistrict(''); }} /></View>
        <View style={opsStyles.grow}><AppTextField label="İlçe" maxLength={100} placeholder="Örn. Merkez" value={district} onChangeText={setDistrict} /></View>
      </View>
      <View style={opsStyles.row}>
        <View style={opsStyles.grow}><AppSelectField label="En az puan" placeholder="Tümü" value={rating} options={[{ value: 0, label: 'Tüm puanlar' }, { value: 3, label: '3+' }, { value: 4, label: '4+' }, { value: 4.5, label: '4,5+' }]} onChange={setRating} /></View>
        <View style={opsStyles.grow}><AppSelectField label="Sıralama" placeholder="Önerilen" value={sort} options={[{ value: 1, label: 'Önerilen' }, { value: 3, label: 'En yüksek puan' }, { value: 4, label: 'İşletme adı' }, ...(coordinates ? [{ value: 2, label: 'En yakın' }] : [])]} onChange={setSort} /></View>
      </View>
      <Toggle label="Şu an açık (şehir veya konum gerekli)" value={open} onChange={setOpen} />
      {open && !coordinates && !city.trim() ? <AppText muted>“Şu an açık” filtresi için şehir yaz veya konumunu kullan.</AppText> : null}
      {coordinates ? <AppSelectField label="Mesafe aralığı" placeholder="25 km" value={radius} options={[5, 10, 25, 50, 100].map(value => ({ value, label: `${value} km` }))} onChange={setRadius} /> : null}
      <View style={opsStyles.row}>
        <AppButton label="Ara / filtreleri uygula" onPress={() => { setApplied(request); setPage(1); setMapId(''); }} />
        <AppButton label={coordinates ? 'Konumu yenile' : 'Konumumu kullan'} variant="secondary" loading={locating} onPress={() => void locate()} />
        {coordinates ? <AppButton label="Konumu temizle" variant="ghost" onPress={() => { setCoordinates(null); if (sort === 2) setSort(1); setApplied(x => ({ ...x, latitude: undefined, longitude: undefined, radiusKilometers: undefined, sort: x.sort === 2 ? 1 : x.sort, openNow: x.openNow && !!x.city })); setPage(1); }} /> : null}
        <AppButton label="Filtreleri temizle" variant="ghost" onPress={clearFilters} />
        {!favoritesOnly ? <AppButton label="Favorilerim" variant="ghost" onPress={() => router.push('/customer/favorites' as Href)} /> : null}
        <AppButton label="Koleksiyonum" variant="ghost" onPress={() => router.push('/customer/library' as Href)} />
      </View>
      <AppText muted>Konum yalnız açık isteğinle alınır. Filtre değişikliklerinden sonra “Uygula”ya bas.</AppText>
      {locationError ? <AppText accessibilityRole="alert">{locationError}</AppText> : null}
      {!favoritesOnly && scope?.mode === 'customer' ? <View style={opsStyles.row}><View style={opsStyles.grow}><AppTextField label="Uygulanan aramayı kaydet" maxLength={80} value={searchName} onChangeText={setSearchName} placeholder="Örn. Merkez kuaförler" /></View><AppButton label="Aramayı kaydet" disabled={!searchName.trim()} loading={save.isPending} variant="secondary" onPress={() => save.mutate()} /></View> : null}
      <OperationFeedback error={favoritesOnly ? unfavorite.error : save.error} success={!favoritesOnly && save.isSuccess} />
    </AppCard>
    <View style={opsStyles.row}><AppText variant="heading">{businesses.data?.totalCount ?? '…'} {favoritesOnly ? 'favori işletme' : 'işletme'}</AppText><AppButton label="Sonuçları yenile" variant="ghost" loading={businesses.isFetching} onPress={() => void businesses.refetch()} /><AppButton label={map ? 'Liste görünümü' : 'Harita görünümü'} selected={map} variant="secondary" onPress={() => setMap(!map)} /></View>
    {businesses.isFetching ? <LoadingState label={businesses.isPlaceholderData ? 'Önceki sonuçlar gösteriliyor · yenileniyor…' : 'İşletmeler yükleniyor…'} /> : null}
    {businesses.error ? <ErrorState message={businesses.error.message} onRetry={() => void businesses.refetch()} /> : null}
    {!businesses.error && !businesses.isPending && !rows.length ? <EmptyState title={favoritesOnly ? 'Gösterilecek favori işletme yok' : 'Bu filtrelerle işletme bulunamadı'} description={favoritesOnly ? 'Filtreleri temizleyebilir veya Keşfet’te bir işletmenin detayından favorilerine ekleyebilirsin.' : 'Filtreleri temizleyip yeniden deneyebilirsin. Onay bekleyen işletmeler, çalışma saatleri kaydedilmiş olsa da listelenmez.'} /> : null}
    {map && selected && !businesses.error ? <><AppText muted>Seçili işletme haritada gösterilir. © OpenStreetMap katkıda bulunanlar. Cihaz konumu bu haritaya gönderilmez.</AppText><BusinessMap latitude={selected.latitude} longitude={selected.longitude} name={selected.businessName} /></> : null}
    {!businesses.error ? <View style={{ flexDirection: width >= 900 ? 'row' : 'column', flexWrap: 'wrap', gap: 16 }}>{rows.map(b => <View key={b.businessId} style={{ width: width >= 900 ? '48%' : '100%', gap: 8 }}><BusinessCard business={b} onPress={() => router.push(`/business/${b.businessId}` as Href)} />{favoritesOnly ? <AppButton label={`${b.businessName} · Favorilerimden çıkar`} variant="ghost" loading={unfavorite.isPending && unfavorite.variables === b.businessId} disabled={unfavorite.isPending || businesses.isPlaceholderData} onPress={() => unfavorite.mutate(b.businessId)} /> : null}{map ? <AppButton label={`${b.businessName} haritada`} selected={selected?.businessId === b.businessId} variant="ghost" onPress={() => setMapId(b.businessId)} /> : null}</View>)}</View> : null}
    <View style={opsStyles.row}><AppButton label="Önceki" variant="ghost" disabled={page <= 1 || businesses.isPlaceholderData} onPress={() => setPage(x => x - 1)} /><AppText>Sayfa {page} / {Math.max(1, businesses.data?.totalPages ?? 1)}</AppText><AppButton label="Sonraki" variant="ghost" disabled={page >= (businesses.data?.totalPages ?? 1) || businesses.isPlaceholderData} onPress={() => setPage(x => x + 1)} /></View>
  </AppScreen>;
}
export function DiscoveryScreen() {
  const epoch = useSessionStore(s => s.sessionEpoch); const { filters } = useLocalSearchParams<{ filters?: string }>();
  return <DiscoveryContent key={`${epoch}:${filters ?? ''}`} />;
}

export function CustomerFavoritesScreen() {
  const scope = useSessionQueryScope();
  return <DiscoveryContent key={`favorites:${JSON.stringify(scope)}`} favoritesOnly />;
}
