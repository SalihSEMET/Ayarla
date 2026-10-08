import { Redirect, useRouter } from 'expo-router';
import { StyleSheet, useWindowDimensions, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { BrandMark } from '@/components/ui/brand-mark';
import { StatusPill } from '@/components/ui/status-pill';
import { palette, radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

const capabilities = [
  {
    eyebrow: 'Müşteri',
    title: 'Yakınındaki doğru hizmeti bul',
    description: 'Konum, puan ve uygunluk üzerinden keşfet; güvenle randevu oluştur.',
  },
  {
    eyebrow: 'Çalışan',
    title: 'Gününü tek ekrandan yönet',
    description: 'Randevularını takip et, çalışma süreni QR ile kaydet ve iletişimde kal.',
  },
  {
    eyebrow: 'İşletme',
    title: 'Operasyonu anlık olarak izle',
    description: 'Ekibini, hizmetlerini, takvimini ve müşteri görüşmelerini yönet.',
  },
] as const;

export default function WelcomeScreen() {
  const router = useRouter();
  const { width } = useWindowDimensions();
  const theme = useAppTheme();
  const mode = useSessionStore((state) => state.mode);
  const status = useSessionStore((state) => state.status);
  const wide = width >= 900;

  if (status === 'authenticated') {
    return <Redirect href={getSessionHome(mode)} />;
  }

  return (
    <AppScreen>
      <View style={styles.header}>
        <BrandMark />
        <StatusPill label="Web · iOS · Android" />
      </View>

      <View style={[styles.hero, wide && styles.heroWide]}>
        <View style={styles.heroCopy}>
          <StatusPill label="Ayarla istemcisi" />
          <AppText style={styles.heroTitle} variant="display">
            Zamanını ayarla,{`\n`}işine odaklan.
          </AppText>
          <AppText muted style={styles.heroDescription}>
            Müşterileri ve hizmet işletmelerini aynı güvenli randevu deneyiminde
            buluşturan yeni nesil platform.
          </AppText>
          <View style={styles.heroActions}>
            <AppButton label="İşletmeleri keşfet" onPress={() => router.push('/discover' as import('expo-router').Href)} />
            <AppButton label="Giriş yap" onPress={() => router.push('/sign-in')} />
            <AppButton
              label="Hesap oluştur"
              onPress={() => router.push('/register')}
              variant="secondary"
            />
            <AppButton
              label="İşletmemi kaydet"
              onPress={() => router.push('/register-business')}
              variant="ghost"
            />
          </View>
        </View>

        <View
          accessibilityElementsHidden
          importantForAccessibility="no-hide-descendants"
          style={[styles.heroVisual, { backgroundColor: theme.primarySoft }]}>
          <View style={[styles.orbit, styles.orbitLarge, { borderColor: theme.primary }]} />
          <View style={[styles.orbit, styles.orbitSmall, { borderColor: theme.primary }]} />
          <View style={[styles.calendar, { backgroundColor: theme.surface }]}>
            <View style={styles.calendarTop}>
              <View style={styles.calendarDot} />
              <View style={styles.calendarDot} />
            </View>
            <View style={styles.calendarGrid}>
              {Array.from({ length: 12 }).map((_, index) => (
                <View
                  key={index}
                  style={[
                    styles.calendarCell,
                    index === 6 && { backgroundColor: theme.primary },
                  ]}
                />
              ))}
            </View>
          </View>
        </View>
      </View>

      <View style={[styles.cards, wide && styles.cardsWide]}>
        {capabilities.map((capability) => (
          <AppCard key={capability.eyebrow} style={styles.card}>
            <AppText style={{ color: theme.primary }} variant="caption">
              {capability.eyebrow.toUpperCase()}
            </AppText>
            <AppText variant="heading">{capability.title}</AppText>
            <AppText muted>{capability.description}</AppText>
          </AppCard>
        ))}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  calendar: {
    borderRadius: radii.lg,
    minHeight: 210,
    padding: spacing.lg,
    transform: [{ rotate: '-5deg' }],
    width: 230,
  },
  calendarCell: {
    backgroundColor: palette.forest100,
    borderRadius: radii.sm,
    height: 30,
    width: 30,
  },
  calendarDot: {
    backgroundColor: palette.amber500,
    borderRadius: radii.pill,
    height: 10,
    width: 10,
  },
  calendarGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
    marginTop: spacing.lg,
  },
  calendarTop: {
    flexDirection: 'row',
    gap: spacing.xs,
  },
  card: {
    flex: 1,
    gap: spacing.sm,
    minWidth: 250,
  },
  cards: {
    gap: spacing.md,
    marginTop: spacing.xl,
  },
  cardsWide: {
    flexDirection: 'row',
  },
  header: {
    alignItems: 'center',
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  hero: {
    gap: spacing.xl,
    marginTop: spacing.xxl,
  },
  heroCopy: {
    flex: 1,
    gap: spacing.lg,
    justifyContent: 'center',
  },
  heroActions: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  heroDescription: {
    fontSize: 18,
    lineHeight: 28,
    maxWidth: 560,
  },
  heroTitle: {
    maxWidth: 650,
  },
  heroVisual: {
    alignItems: 'center',
    borderRadius: radii.lg,
    flex: 0.8,
    justifyContent: 'center',
    minHeight: 330,
    overflow: 'hidden',
    position: 'relative',
  },
  heroWide: {
    alignItems: 'stretch',
    flexDirection: 'row',
    minHeight: 430,
  },
  orbit: {
    borderRadius: radii.pill,
    borderWidth: 1,
    opacity: 0.18,
    position: 'absolute',
  },
  orbitLarge: {
    height: 420,
    width: 420,
  },
  orbitSmall: {
    height: 310,
    width: 310,
  },
});
