import { keepPreviousData, useQuery } from '@tanstack/react-query';
import * as Location from 'expo-location';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { BusinessSortOption } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';

import { BusinessCard } from '../components/business-card';

type Coordinates = {
  latitude: number;
  longitude: number;
};

export function DiscoveryScreen() {
  const router = useRouter();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [draftSearch, setDraftSearch] = useState('');
  const [search, setSearch] = useState('');
  const [openNow, setOpenNow] = useState(false);
  const [coordinates, setCoordinates] = useState<Coordinates | null>(null);
  const [locationError, setLocationError] = useState<string | null>(null);
  const [locating, setLocating] = useState(false);
  const [page, setPage] = useState(1);

  const businesses = useQuery({
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      customerApi.searchBusinesses(
        {
          latitude: coordinates?.latitude,
          longitude: coordinates?.longitude,
          openNow: openNow && Boolean(coordinates),
          page,
          pageSize: 12,
          radiusKilometers: coordinates ? 25 : undefined,
          search: search || undefined,
          sort: coordinates
            ? BusinessSortOption.Distance
            : BusinessSortOption.Recommended,
        },
        signal,
      ),
    queryKey: queryKeys.customer.discovery.search(queryScope, {
      coordinates,
      openNow,
      page,
      search,
    }),
  });

  const requestMyLocation = async () => {
    setLocating(true);
    setLocationError(null);
    try {
      const permission = await Location.requestForegroundPermissionsAsync();
      if (!permission.granted) {
        setLocationError('Yakındaki işletmeler için konum izni vermelisin.');
        return;
      }
      const position = await Location.getCurrentPositionAsync({
        accuracy: Location.Accuracy.Balanced,
      });
      setCoordinates({
        latitude: position.coords.latitude,
        longitude: position.coords.longitude,
      });
      setPage(1);
    } catch {
      setLocationError('Konum şu anda alınamadı. Aramayla devam edebilirsin.');
    } finally {
      setLocating(false);
    }
  };

  const submitSearch = () => {
    setPage(1);
    setSearch(draftSearch.trim());
  };

  const errorMessage =
    businesses.error instanceof ApiError ? businesses.error.message : undefined;

  return (
    <AppScreen>
      <AppTopBar eyebrow="Müşteri" title="Keşfet" />
      <View style={styles.hero}>
        <SectionHeading
          description="Konumuna, puanına ve gerçek uygunluğuna göre sana en uygun işletmeyi bul."
          title="Bugün ne ayarlamak istersin?"
        />
        <View style={styles.searchRow}>
          <View style={styles.searchField}>
            <AppTextField
              label="İşletme, kategori veya mahalle ara"
              onChangeText={setDraftSearch}
              onSubmitEditing={submitSearch}
              placeholder="Kuaför, bakım, masaj…"
              returnKeyType="search"
              value={draftSearch}
            />
          </View>
          <AppButton label="Ara" onPress={submitSearch} />
        </View>
        <View style={styles.filterRow}>
          <AppButton
            label={coordinates ? 'Konum kullanılıyor' : 'Konumumu kullan'}
            loading={locating}
            onPress={() => void requestMyLocation()}
            variant="secondary"
          />
          <AppButton
            label={openNow ? 'Yalnız açık olanlar' : 'Şu an açık'}
            selected={openNow}
            disabled={!coordinates}
            onPress={() => {
              if (coordinates) setOpenNow((value) => !value);
              setPage(1);
            }}
            variant={openNow ? 'primary' : 'ghost'}
          />
          {coordinates ? (
            <AppButton
              label="Konumu temizle"
              onPress={() => {
                setCoordinates(null);
                setOpenNow(false);
                setPage(1);
              }}
              variant="ghost"
            />
          ) : null}
        </View>
        {!coordinates ? <AppText muted variant="caption">Şu an açık filtresi için konumunu paylaşmalısın. Konum olmadan işletme, kategori veya mahalle adıyla arayabilirsin.</AppText> : null}
        {locationError ? (
          <AppText style={{ color: theme.danger }} accessibilityRole="alert" variant="caption">
            {locationError}
          </AppText>
        ) : null}
      </View>

      {businesses.isPending ? <LoadingState label="İşletmeler aranıyor…" /> : null}
      {businesses.isFetching && !businesses.isPending ? <AppText accessibilityLiveRegion="polite" muted>Sonuçlar yenileniyor; önceki sonuçlar geçici olarak gösteriliyor.</AppText> : null}
      {businesses.isError ? (
        <ErrorState message={errorMessage} onRetry={() => void businesses.refetch()} />
      ) : null}
      {businesses.data?.items.length === 0 ? (
        <EmptyState
          description="Filtrelerini genişlet veya farklı bir arama yap."
          title="Bu aramaya uygun işletme bulunamadı"
        />
      ) : null}
      {businesses.data?.items.length ? (
        <View style={styles.results}>
          <View style={styles.resultsHeader}>
            <AppText variant="bodyStrong">
              {businesses.data.totalCount} işletme
            </AppText>
            <AppText muted variant="caption">
              {coordinates ? 'Mesafeye göre' : 'Önerilen sıralama'}
            </AppText>
          </View>
          {businesses.data.items.map((business) => (
            <BusinessCard
              business={business}
              key={business.businessId}
              onPress={() =>
                router.push({
                  pathname: '/customer/business/[businessId]',
                  params: { businessId: business.businessId },
                })
              }
            />
          ))}
          <View style={styles.pagination}>
            <AppButton
              disabled={page <= 1 || businesses.isPlaceholderData}
              label="Önceki"
              onPress={() => setPage((value) => Math.max(1, value - 1))}
              variant="ghost"
            />
            <AppText muted variant="caption">
              {businesses.data.page} / {Math.max(1, businesses.data.totalPages)}
            </AppText>
            <AppButton
              disabled={page >= businesses.data.totalPages || businesses.isPlaceholderData}
              label="Sonraki"
              onPress={() => setPage((value) => value + 1)}
              variant="ghost"
            />
          </View>
        </View>
      ) : null}
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  filterRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  hero: {
    gap: spacing.lg,
    paddingBottom: spacing.xl,
    paddingTop: spacing.xxl,
  },
  pagination: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
    paddingVertical: spacing.md,
  },
  results: {
    gap: spacing.md,
  },
  resultsHeader: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  searchField: {
    flex: 1,
    minWidth: 240,
  },
  searchRow: {
    alignItems: 'flex-end',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
});
