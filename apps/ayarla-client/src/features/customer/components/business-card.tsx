import { Image } from 'expo-image';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { StatusPill } from '@/components/ui/status-pill';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import type { PublicBusiness } from '@/services/api/contracts';
import { mediaUrl } from '@/services/api/marketplace-api';

type BusinessCardProps = {
  business: PublicBusiness;
  onPress: () => void;
  showOpeningStatus?: boolean;
};

export function BusinessCard({ business, onPress, showOpeningStatus = true }: BusinessCardProps) {
  const theme = useAppTheme();

  return (
    <Pressable
      accessibilityLabel={`${business.businessName} işletmesini görüntüle`}
      accessibilityRole="button"
      onPress={onPress}
      style={({ pressed }) => pressed && styles.pressed}>
      <AppCard style={styles.card}>
        <View style={[styles.logo, { backgroundColor: theme.primarySoft }]}>
          {mediaUrl(business.logoUrl) ? <Image source={mediaUrl(business.logoUrl)} style={styles.logo} contentFit="cover" accessibilityLabel={`${business.businessName} logosu`} /> : <AppText style={{ color: theme.primary }} variant="title">
            {business.businessName.slice(0, 1).toLocaleUpperCase('tr-TR')}
          </AppText>}
        </View>
        <View style={styles.copy}>
          <View style={styles.titleRow}>
            <View style={styles.titleCopy}>
              <AppText variant="heading">{business.businessName}</AppText>
              <AppText muted variant="caption">
                {business.category} · {business.district}, {business.city}
              </AppText>
            </View>
            {showOpeningStatus ? <StatusPill
              label={business.isOpenNow ? 'Şu an açık' : 'Kapalı'}
              tone={business.isOpenNow ? 'success' : 'neutral'}
            /> : null}
          </View>
          <View style={styles.metaRow}>
            <AppText variant="bodyStrong">★ {business.averageRating.toFixed(1)}</AppText>
            <AppText muted variant="caption">
              {business.reviewCount} değerlendirme
            </AppText>
            {business.distanceKilometers !== null ? (
              <AppText muted variant="caption">
                {business.distanceKilometers.toFixed(1)} km
              </AppText>
            ) : null}
          </View>
        </View>
      </AppCard>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  card: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.md,
  },
  copy: {
    flex: 1,
    gap: spacing.sm,
  },
  logo: {
    alignItems: 'center',
    borderRadius: radii.md,
    height: 64,
    justifyContent: 'center',
    width: 64,
  },
  metaRow: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  pressed: {
    opacity: 0.78,
  },
  titleCopy: {
    flex: 1,
    gap: spacing.xxs,
  },
  titleRow: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
    justifyContent: 'space-between',
  },
});
