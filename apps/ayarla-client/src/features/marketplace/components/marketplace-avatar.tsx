import { Image } from 'expo-image';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppText } from '@/components/ui/app-text';
import { radii } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { mediaUrl } from '@/services/api/marketplace-api';
import { demoHeaders } from '@/services/demo/demo-visit';

type MarketplaceAvatarProps = {
  label: string;
  name: string;
  path: string | null | undefined;
  portrait?: boolean;
  size?: number;
};

export function MarketplaceAvatar(props: MarketplaceAvatarProps) {
  // A replaced media URL gets fresh loading/error state without a prop-sync effect.
  return <AvatarImage key={props.path ?? 'no-photo'} {...props} />;
}

function AvatarImage({ label, name, path, portrait = false, size = 64 }: MarketplaceAvatarProps) {
  const theme = useAppTheme();
  const [failed, setFailed] = useState(false);
  const source = mediaUrl(path);
  const initials = name.trim().split(/\s+/).slice(0, 2)
    .map(word => word.slice(0, 1)).join('').toLocaleUpperCase('tr-TR');

  return (
    <View style={[styles.frame, {
      backgroundColor: theme.primarySoft,
      borderColor: theme.border,
      borderRadius: portrait ? size / 2 : radii.md,
      height: size,
      width: size,
    }]}>
      {source && !failed ? (
        <Image
          accessibilityLabel={label}
          cachePolicy="none"
          contentFit={portrait ? 'cover' : 'contain'}
          onError={() => setFailed(true)}
          source={{ uri: source, headers: demoHeaders() }}
          style={StyleSheet.absoluteFill}
        />
      ) : (
        <AppText
          accessibilityLabel={`${label}: ${failed ? 'görsel yüklenemedi' : 'görsel eklenmemiş'}`}
          style={{ color: theme.primary, fontSize: size * 0.28 }}
          variant="bodyStrong">
          {initials || '?'}
        </AppText>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  frame: {
    alignItems: 'center',
    borderWidth: 1,
    flexShrink: 0,
    justifyContent: 'center',
    overflow: 'hidden',
  },
});
