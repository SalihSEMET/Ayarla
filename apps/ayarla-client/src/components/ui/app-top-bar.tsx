import { type Href } from 'expo-router';
import { type ReactNode } from 'react';
import { StyleSheet, View } from 'react-native';

import { spacing } from '@/constants/theme';

import { AppBackButton } from './app-back-button';
import { AppText } from './app-text';
import { BrandMark } from './brand-mark';

type AppTopBarProps = {
  actions?: ReactNode;
  backHref?: Href;
  eyebrow?: string;
  title?: string;
};

export function AppTopBar({ actions, backHref, eyebrow, title }: AppTopBarProps) {
  return (
    <View style={styles.bar}>
      <View style={styles.brandArea}>
        <BrandMark />
        {title ? (
          <View>
            {eyebrow ? (
              <AppText muted variant="caption">
                {eyebrow}
              </AppText>
            ) : null}
            <AppText variant="bodyStrong">{title}</AppText>
          </View>
        ) : null}
      </View>
      {actions || backHref ? (
        <View style={styles.actions}>
          {actions}
          {backHref ? <AppBackButton fallbackHref={backHref} /> : null}
        </View>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  actions: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.sm,
  },
  bar: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  brandArea: {
    alignItems: 'center',
    flexDirection: 'row',
    flexShrink: 1,
    gap: spacing.lg,
  },
});
