import { resolveApiUrl } from '../api-config';

const localWeb = {
  development: true,
  platform: 'web',
  webHostname: 'localhost',
} as const;

describe('resolveApiUrl', () => {
  it.each(['localhost', '127.0.0.1', '[::1]'])(
    'uses the HTTP launch profile for unconfigured local web development on %s',
    (webHostname) => {
      expect(resolveApiUrl({ ...localWeb, webHostname })).toBe(`http://${webHostname}:5165`);
    },
  );

  it('treats a blank API setting as unconfigured', () => {
    expect(resolveApiUrl({ ...localWeb, configuredUrl: '  ' })).toBe('http://localhost:5165');
  });

  it('honors an explicitly configured HTTPS API without downgrading it', () => {
    expect(resolveApiUrl({
      ...localWeb,
      configuredUrl: ' https://localhost:7181/ ',
    })).toBe('https://localhost:7181');
  });

  it('does not redirect a configured remote HTTP API to the browser loopback host', () => {
    expect(resolveApiUrl({
      ...localWeb,
      configuredUrl: 'http://192.168.1.50:5165/',
    })).toBe('http://192.168.1.50:5165');
  });

  it('preserves a configured deployed HTTPS API', () => {
    expect(resolveApiUrl({
      ...localWeb,
      configuredUrl: 'https://api-staging.ayarla.app/',
    })).toBe('https://api-staging.ayarla.app');
  });

  it('aligns an explicitly configured loopback HTTP API with the local web host', () => {
    expect(resolveApiUrl({
      ...localWeb,
      configuredUrl: 'http://localhost:5165',
      webHostname: '127.0.0.1',
    })).toBe('http://127.0.0.1:5165');
  });

  it('does not enable the local HTTP fallback in a production web bundle', () => {
    expect(resolveApiUrl({ ...localWeb, development: false })).toBe('https://localhost:7181');
  });

  it('keeps the existing native default and does not rewrite native API hosts', () => {
    expect(resolveApiUrl({ ...localWeb, platform: 'ios' })).toBe('https://localhost:7181');
    expect(resolveApiUrl({
      ...localWeb,
      configuredUrl: 'http://127.0.0.1:5165',
      platform: 'android',
    })).toBe('http://127.0.0.1:5165');
  });

  it('does not enable the local HTTP fallback on a deployed web host', () => {
    expect(resolveApiUrl({
      ...localWeb,
      webHostname: 'staging.ayarla.app',
    })).toBe('https://localhost:7181');
  });

  it('keeps the HTTPS default when there is no browser hostname', () => {
    expect(resolveApiUrl({ development: true, platform: 'web' })).toBe('https://localhost:7181');
  });

  it.each(['/api', 'ftp://localhost:5165', 'not a URL'])(
    'rejects an invalid API address: %s',
    (configuredUrl) => {
      expect(() => resolveApiUrl({ ...localWeb, configuredUrl })).toThrow(
        'EXPO_PUBLIC_API_URL must be an absolute HTTP or HTTPS address.',
      );
    },
  );
});
