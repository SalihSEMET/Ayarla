import { Platform } from 'react-native';

export const palette = {
  forest950: '#08261F',
  forest900: '#0A3D32',
  forest700: '#0E7C66',
  forest600: '#12977B',
  forest100: '#DDF3EC',
  forest50: '#EFFAF6',
  ink950: '#17211E',
  ink700: '#3D4A46',
  ink500: '#6A7772',
  ink300: '#AAB4B0',
  canvas: '#F5F7F5',
  surface: '#FFFFFF',
  line: '#DEE5E1',
  amber500: '#EFAF38',
  amber100: '#FFF1D5',
  red600: '#C63D4A',
  red100: '#FCE8EA',
  blue600: '#2E6DB4',
  blue100: '#E7F0FA',
  white: '#FFFFFF',
  black: '#000000',
} as const;

export const colors = {
  light: {
    background: palette.canvas,
    surface: palette.surface,
    surfaceMuted: palette.forest50,
    text: palette.ink950,
    textMuted: palette.ink500,
    border: palette.line,
    primary: palette.forest700,
    primaryPressed: palette.forest900,
    primarySoft: palette.forest100,
    onPrimary: palette.white,
    danger: palette.red600,
    dangerSoft: palette.red100,
    warning: palette.amber500,
    warningSoft: palette.amber100,
    info: palette.blue600,
    infoSoft: palette.blue100,
  },
  dark: {
    background: '#08130F',
    surface: '#10211B',
    surfaceMuted: '#15372C',
    text: '#F2F7F4',
    textMuted: '#AABBB4',
    border: '#29473C',
    primary: '#4CC5A4',
    primaryPressed: '#75D9BD',
    primarySoft: '#153F33',
    onPrimary: palette.forest950,
    danger: '#FF8993',
    dangerSoft: '#4A2228',
    warning: '#F4C96D',
    warningSoft: '#46381C',
    info: '#83B7EF',
    infoSoft: '#1A3552',
  },
} as const;

export type AppTheme = typeof colors.light;

export const spacing = {
  xxs: 4,
  xs: 8,
  sm: 12,
  md: 16,
  lg: 24,
  xl: 32,
  xxl: 48,
  hero: 72,
} as const;

export const radii = {
  sm: 10,
  md: 16,
  lg: 24,
  pill: 999,
} as const;

export const typography = {
  display: {
    fontSize: 42,
    lineHeight: 48,
    fontWeight: '800' as const,
    letterSpacing: -1.2,
  },
  title: {
    fontSize: 28,
    lineHeight: 34,
    fontWeight: '800' as const,
    letterSpacing: -0.5,
  },
  heading: {
    fontSize: 21,
    lineHeight: 27,
    fontWeight: '700' as const,
  },
  body: {
    fontSize: 16,
    lineHeight: 24,
    fontWeight: '400' as const,
  },
  bodyStrong: {
    fontSize: 16,
    lineHeight: 24,
    fontWeight: '700' as const,
  },
  caption: {
    fontSize: 13,
    lineHeight: 18,
    fontWeight: '500' as const,
  },
} as const;

export const shadows = Platform.select({
  web: {
    card: {
      boxShadow: '0 16px 44px rgba(16, 51, 42, 0.08)',
    },
  },
  default: {
    card: {
      shadowColor: palette.forest950,
      shadowOffset: { width: 0, height: 10 },
      shadowOpacity: 0.08,
      shadowRadius: 20,
      elevation: 3,
    },
  },
})!;

export const layout = {
  contentMaxWidth: 1180,
  formMaxWidth: 520,
  tapTarget: 48,
} as const;
