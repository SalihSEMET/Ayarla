import { Link } from 'expo-router';
import { type ReactNode } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { BrandMark } from '@/components/ui/brand-mark';
import { layout, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

type AuthShellProps = {
  children: ReactNode;
  description: string;
  footer?: ReactNode;
  title: string;
};

export function AuthShell({ children, description, footer, title }: AuthShellProps) {
  const theme = useAppTheme();

  return (
    <AppScreen contentStyle={styles.screen}>
      <Link accessibilityLabel="Ana sayfaya dön" href="/">
        <BrandMark />
      </Link>
      <View style={styles.centerColumn}>
        <View style={styles.heading}>
          <AppText variant="title">{title}</AppText>
          <AppText muted>{description}</AppText>
        </View>
        <AppCard style={styles.card}>
          <View style={styles.form}>{children}</View>
        </AppCard>
        {footer ? <View style={styles.footer}>{footer}</View> : null}
        <AppText muted style={styles.securityNote} variant="caption">
          Oturum bilgilerin güvenli bağlantı üzerinden işlenir. Ayarla şifreni hiçbir
          zaman mesaj veya telefon yoluyla istemez.
        </AppText>
      </View>
      <View style={[styles.glow, { backgroundColor: theme.primarySoft }]} />
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  card: {
    width: '100%',
  },
  centerColumn: {
    alignSelf: 'center',
    gap: spacing.lg,
    marginTop: spacing.xxl,
    maxWidth: layout.formMaxWidth,
    width: '100%',
    zIndex: 1,
  },
  footer: {
    alignItems: 'center',
  },
  form: {
    gap: spacing.md,
  },
  glow: {
    borderRadius: 999,
    height: 360,
    opacity: 0.55,
    position: 'absolute',
    right: -210,
    top: 70,
    width: 360,
  },
  heading: {
    gap: spacing.xs,
  },
  screen: {
    overflow: 'hidden',
  },
  securityNote: {
    lineHeight: 19,
    textAlign: 'center',
  },
});
