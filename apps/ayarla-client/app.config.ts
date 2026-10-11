import type { ConfigContext, ExpoConfig } from 'expo/config';

export default ({ config }: ConfigContext): ExpoConfig => {
  const allowDevelopmentHttp = process.env.EXPO_PUBLIC_ALLOW_HTTP === 'true';
  const internalProfile = ['development', 'development-simulator', 'preview', 'preview-simulator']
    .includes(process.env.EAS_BUILD_PROFILE ?? '');
  const allowManualAttendance = internalProfile && process.env.AYARLA_ALLOW_MANUAL_ATTENDANCE === 'true';
  const developmentTransport = allowDevelopmentHttp
    ? {
        NSAppTransportSecurity: {
          NSAllowsArbitraryLoads: true,
          NSAllowsLocalNetworking: true,
        },
      }
    : {};

  return {
    ...config,
    // Dynamic demo entities cannot be enumerated at build time. Keep the normal
    // static export and native builds unchanged; portfolio hosting uses a SPA.
    web: {
      ...config.web,
      ...(process.env.AYARLA_PORTFOLIO_BUILD === 'true' ? { output: 'single' as const } : {}),
    },
    extra: { ...config.extra, allowManualAttendance },
    android: {
      ...config.android,
      usesCleartextTraffic: allowDevelopmentHttp,
    },
    ios: {
      ...config.ios,
      infoPlist: {
        ...config.ios?.infoPlist,
        ...developmentTransport,
      },
    },
  } as ExpoConfig;
};
