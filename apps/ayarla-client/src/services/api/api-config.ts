import { Platform } from 'react-native';

const fallbackApiUrl = 'https://localhost:7181';
const localWebHosts = new Set(['localhost', '127.0.0.1', '[::1]']);

function applyLocalWebApiHost(url: URL) {
  if (
    Platform.OS !== 'web' ||
    typeof window === 'undefined' ||
    !localWebHosts.has(window.location.hostname) ||
    url.protocol !== 'http:'
  ) {
    return;
  }

  url.hostname = window.location.hostname;
}

function resolveApiUrl() {
  const configuredUrl = process.env.EXPO_PUBLIC_API_URL?.trim() || fallbackApiUrl;

  try {
    const parsed = new URL(configuredUrl);
    if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
      throw new Error('Unsupported API protocol.');
    }

    applyLocalWebApiHost(parsed);

    return parsed.toString().replace(/\/$/, '');
  } catch {
    throw new Error(
      'EXPO_PUBLIC_API_URL must be an absolute HTTP or HTTPS address.',
    );
  }
}

export const apiConfig = {
  baseUrl: resolveApiUrl(),
} as const;

export function getHubUrl(path: string) {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`;
  return `${apiConfig.baseUrl}${normalizedPath}`;
}
