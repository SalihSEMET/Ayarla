import { apiRequest, ApiError } from '../api-client';

const fetchMock = jest.fn();

function response(
  status: number,
  payload?: unknown,
): Pick<Response, 'headers' | 'ok' | 'status' | 'text'> {
  return {
    headers: new Headers(
      payload === undefined ? undefined : { 'content-type': 'application/json' },
    ),
    ok: status >= 200 && status < 300,
    status,
    text: async () => (payload === undefined ? '' : JSON.stringify(payload)),
  };
}

describe('apiRequest', () => {
  beforeEach(() => {
    fetchMock.mockReset();
    globalThis.fetch = fetchMock;
  });

  afterEach(() => {
    jest.useRealTimers();
  });

  it('serializes JSON and attaches the bearer token', async () => {
    fetchMock.mockResolvedValue(response(200, { id: 'appointment-1' }));

    const result = await apiRequest<{ id: string }>('/api/example', {
      accessToken: 'access-token',
      body: { value: 42 },
      method: 'POST',
    });

    expect(result).toEqual({ id: 'appointment-1' });
    expect(fetchMock).toHaveBeenCalledWith(
      'https://localhost:7181/api/example',
      expect.objectContaining({
        body: JSON.stringify({ value: 42 }),
        method: 'POST',
      }),
    );
    const headers = fetchMock.mock.calls[0]?.[1]?.headers as Headers;
    expect(headers.get('Authorization')).toBe('Bearer access-token');
  });

  it('maps API messages to typed errors', async () => {
    fetchMock.mockResolvedValue(response(403, { message: 'Access denied.' }));

    await expect(apiRequest('/api/example')).rejects.toEqual(
      expect.objectContaining<ApiError>({
        message: 'Access denied.',
        name: 'ApiError',
        status: 403,
      }),
    );
  });

  it('aborts an unreachable API request instead of loading forever', async () => {
    jest.useFakeTimers();
    fetchMock.mockImplementation(
      (_url: string, init: RequestInit) =>
        new Promise((_resolve, reject) => {
          init.signal?.addEventListener('abort', () => reject(new Error('aborted')));
        }),
    );

    const request = expect(apiRequest('/api/locations/provinces')).rejects.toEqual(
      expect.objectContaining<ApiError>({
        message:
          'Sunucu zamanında yanıt vermedi. API servisinin çalıştığını kontrol edip tekrar dene.',
        name: 'ApiError',
        status: 0,
      }),
    );
    await jest.advanceTimersByTimeAsync(15000);

    await request;
  });
});
