const fallbackApiUrl = 'https://localhost:7181';

function resolveApiUrl() {
  const configuredUrl = process.env.EXPO_PUBLIC_API_URL?.trim() || fallbackApiUrl;

  try {
    const parsed = new URL(configuredUrl);
    if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
      throw new Error('Unsupported API protocol.');
    }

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
