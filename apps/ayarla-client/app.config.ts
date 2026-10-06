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
