import { Platform } from 'react-native';

const fallbackApiUrl = 'https://localhost:7181';
const localDevelopmentApiUrl = 'http://localhost:5165';
const localWebHosts = new Set(['localhost', '127.0.0.1', '[::1]']);

type ApiUrlOptions = {
  configuredUrl?: string;
  development: boolean;
  platform: typeof Platform.OS;
  webHostname?: string;
};

function applyLocalWebApiHost(url: URL, webHostname?: string) {
  if (
    !webHostname ||
    !localWebHosts.has(webHostname) ||
    !localWebHosts.has(url.hostname) ||
    url.protocol !== 'http:'
  ) {
    return;
  }

  url.hostname = webHostname;
}

export function resolveApiUrl(options: ApiUrlOptions) {
  const webHostname = options.platform === 'web' ? options.webHostname : undefined;
  const localWebDevelopment = options.development && !!webHostname && localWebHosts.has(webHostname);
  const defaultUrl = localWebDevelopment ? localDevelopmentApiUrl : fallbackApiUrl;
  const configuredUrl = options.configuredUrl?.trim() || defaultUrl;

  try {
    const parsed = new URL(configuredUrl);
    if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
      throw new Error('Unsupported API protocol.');
    }

    applyLocalWebApiHost(parsed, webHostname);

    return parsed.toString().replace(/\/$/, '');
  } catch {
    throw new Error(
      'EXPO_PUBLIC_API_URL must be an absolute HTTP or HTTPS address.',
    );
  }
}

export const apiConfig = {
  baseUrl: resolveApiUrl({
    configuredUrl: process.env.EXPO_PUBLIC_API_URL,
    development: __DEV__,
    platform: Platform.OS,
    webHostname: Platform.OS === 'web' && typeof window !== 'undefined' ? window.location?.hostname : undefined,
  }),
} as const;

export function getHubUrl(path: string) {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`;
  return `${apiConfig.baseUrl}${normalizedPath}`;
}
