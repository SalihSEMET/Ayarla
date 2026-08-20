import type { ConfigContext, ExpoConfig } from 'expo/config';

export default ({ config }: ConfigContext): ExpoConfig => {
  const allowDevelopmentHttp = process.env.EXPO_PUBLIC_ALLOW_HTTP === 'true';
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
