import { Image } from 'expo-image';
import { useState } from 'react';
import { ActivityIndicator, StyleSheet, View, type ViewStyle } from 'react-native';

import { AppText } from '@/components/ui/app-text';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { mediaUrl, type MediaItem } from '@/services/api/marketplace-api';
import { demoHeaders } from '@/services/demo/demo-visit';

type ProfileGalleryProps = {
  businessName: string;
  media: MediaItem[] | undefined;
};

export function ProfileGallery({ businessName, media }: ProfileGalleryProps) {
  const [width, setWidth] = useState(0);
  // API/database enumeration order must not determine the cover's position.
  const photos = (media ?? []).filter(item => item.kind === 'cover' || item.kind === 'gallery')
    .sort((a, b) => Number(b.kind === 'cover') - Number(a.kind === 'cover') || a.id.localeCompare(b.id));
  const twoColumns = width >= 720 && photos.length > 1;
  const cardWidth: ViewStyle['width'] = twoColumns ? (width - spacing.md) / 2 : '100%';

  if (photos.length === 0) return null;

  return (
    <View style={styles.section}>
      <View style={styles.heading}>
        <AppText variant="heading">İşletmeden fotoğraflar</AppText>
        <AppText muted variant="caption">{photos.length} fotoğraf</AppText>
      </View>
      <View onLayout={event => setWidth(event.nativeEvent.layout.width)} style={styles.grid}>
        {photos.map((item, index) => (
          <GalleryPhoto
            key={`${item.id}:${item.url}`}
            label={item.kind === 'cover' ? `${businessName} kapak fotoğrafı` : `${businessName} galeri fotoğrafı ${index + 1}`}
            item={item}
            width={cardWidth}
          />
        ))}
      </View>
    </View>
  );
}

function GalleryPhoto({ item, label, width }: { item: MediaItem; label: string; width: ViewStyle['width'] }) {
  const theme = useAppTheme();
  const [aspectRatio, setAspectRatio] = useState(3 / 2);
  const [status, setStatus] = useState<'loading' | 'ready' | 'error'>('loading');
  const source = mediaUrl(item.url);
  const failed = !source || status === 'error';

  return (
    <View style={[styles.card, { width, backgroundColor: theme.surface, borderColor: theme.border }]}>
      <View style={[styles.photo, { aspectRatio, backgroundColor: theme.surfaceMuted }]}>
        {failed ? (
          <AppText muted accessibilityRole="alert" style={styles.feedback} variant="caption">
            Fotoğraf yüklenemedi. Sayfayı yeniden yükleyebilirsin.
          </AppText>
        ) : (
          <>
            <Image
              accessibilityLabel={label}
              cachePolicy="none"
              contentFit="contain"
              onError={() => setStatus('error')}
              onLoad={({ source: dimensions }) => {
                if (dimensions.width > 0 && dimensions.height > 0) {
                  // Bound extreme uploads, but never crop their pixels (contain).
                  setAspectRatio(Math.max(0.6, Math.min(2, dimensions.width / dimensions.height)));
                }
                setStatus('ready');
              }}
              source={{ uri: source, headers: demoHeaders() }}
              style={StyleSheet.absoluteFill}
            />
            {status === 'loading' ? <ActivityIndicator accessibilityLabel="Fotoğraf yükleniyor" color={theme.primary} /> : null}
          </>
        )}
      </View>
      <AppText muted style={styles.caption} variant="caption">
        {item.kind === 'cover' ? 'Kapak fotoğrafı' : 'İşletme galerisi'}
      </AppText>
    </View>
  );
}

const styles = StyleSheet.create({
  caption: { paddingHorizontal: spacing.sm, paddingVertical: spacing.xs },
  card: { borderRadius: radii.md, borderWidth: 1, overflow: 'hidden' },
  feedback: { padding: spacing.md, textAlign: 'center' },
  grid: { alignItems: 'flex-start', flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  heading: { alignItems: 'center', flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm, justifyContent: 'space-between' },
  photo: { alignItems: 'center', justifyContent: 'center', width: '100%' },
  section: { gap: spacing.sm, paddingBottom: spacing.md },
});
