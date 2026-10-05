import {
  apiRequest,
  ApiError,
  getApiFieldValidationErrors,
} from '../api-client';

const fetchMock = jest.fn();

function response(
  status: number,
  payload?: unknown,
  contentType = 'application/json',
): Pick<Response, 'headers' | 'ok' | 'status' | 'text'> {
  return {
    headers: new Headers(
      payload === undefined ? undefined : { 'content-type': contentType },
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
        errorCode: null,
        fieldErrors: {},
        message: 'Access denied.',
        name: 'ApiError',
        retryAfterMilliseconds: null,
        status: 403,
        traceId: null,
      }),
    );
  });

  it('exposes Retry-After seconds for bounded refresh backoff', async () => {
    const throttledResponse = response(429, { message: 'Slow down.' });
    throttledResponse.headers.set('retry-after', '2');
    fetchMock.mockResolvedValue(throttledResponse);

    await expect(apiRequest('/api/auth/refresh')).rejects.toEqual(
      expect.objectContaining<ApiError>({
        errorCode: null,
        fieldErrors: {},
        message: 'Slow down.',
        name: 'ApiError',
        retryAfterMilliseconds: 2_000,
        status: 429,
        traceId: null,
      }),
    );
  });

  it('maps ProblemDetails extensions and validation errors', async () => {
    fetchMock.mockResolvedValue(
      response(
        422,
        {
          detail: 'Gönderilen alanları kontrol et.',
          errorCode: 'validation_failed',
          errors: {
            Email: ['Geçerli bir e-posta adresi gir.'],
            password: ['Şifre çok kısa.'],
          },
          message: 'Legacy generic message.',
          status: 422,
          title: 'Doğrulama başarısız.',
          traceId: 'trace-123',
          type: 'https://errors.ayarla.app/validation-failed',
        },
        'application/problem+json; charset=utf-8',
      ),
    );

    const request = apiRequest('/api/example');

    await expect(request).rejects.toEqual(
      expect.objectContaining<ApiError>({
        errorCode: 'validation_failed',
        fieldErrors: {
          Email: ['Geçerli bir e-posta adresi gir.'],
          password: ['Şifre çok kısa.'],
        },
        message: 'Gönderilen alanları kontrol et.',
        name: 'ApiError',
        retryAfterMilliseconds: null,
        status: 422,
        traceId: 'trace-123',
      }),
    );
  });

  it('parses vendor +json errors and uses the first field error before a generic title', async () => {
    fetchMock.mockResolvedValue(
      response(
        400,
        {
          errors: { OwnerEmail: ['Bu e-posta adresi zaten kullanımda.'] },
          title: 'One or more validation errors occurred.',
        },
        'application/vnd.ayarla.error+json',
      ),
    );

    await expect(apiRequest('/api/example')).rejects.toEqual(
      expect.objectContaining<ApiError>({
        errorCode: null,
        fieldErrors: { OwnerEmail: ['Bu e-posta adresi zaten kullanımda.'] },
        message: 'Bu e-posta adresi zaten kullanımda.',
        name: 'ApiError',
        retryAfterMilliseconds: null,
        status: 400,
        traceId: null,
      }),
    );
  });

  it('looks up field validation errors case-insensitively', () => {
    const error = new ApiError(400, 'Doğrulama başarısız.', {
      errors: { OwnerEmail: ['Geçerli bir e-posta adresi gir.'] },
    });

    expect(getApiFieldValidationErrors(error, 'owneremail')).toEqual([
      'Geçerli bir e-posta adresi gir.',
    ]);
    expect(getApiFieldValidationErrors(error, 'OWNEREMAIL')).toEqual([
      'Geçerli bir e-posta adresi gir.',
    ]);
    expect(getApiFieldValidationErrors(error, 'password')).toEqual([]);
    expect(getApiFieldValidationErrors(new Error('başarısız'), 'ownerEmail')).toEqual([]);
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
        errorCode: null,
        fieldErrors: {},
        message:
          'Sunucu zamanında yanıt vermedi. API servisinin çalıştığını kontrol edip tekrar dene.',
        name: 'ApiError',
        retryAfterMilliseconds: null,
        status: 0,
        traceId: null,
      }),
    );
    await jest.advanceTimersByTimeAsync(15000);

    await request;
  });

  it('forwards caller cancellation to the active fetch request', async () => {
    const caller = new AbortController();
    const fetchState: { signal?: AbortSignal } = {};
    fetchMock.mockImplementation(
      (_url: string, init: RequestInit) =>
        new Promise((_resolve, reject) => {
          fetchState.signal = init.signal as AbortSignal;
          init.signal?.addEventListener('abort', () => reject(new Error('aborted')));
        }),
    );

    const request = apiRequest('/api/example', { signal: caller.signal });
    expect(fetchState.signal).toBeDefined();
    expect(fetchState.signal?.aborted).toBe(false);

    caller.abort();

    await expect(request).rejects.toBeDefined();
    expect(fetchState.signal?.aborted).toBe(true);
  });

  it('keeps the request deadline active while reading the response body', async () => {
    jest.useFakeTimers();
    const fetchState: { signal?: AbortSignal } = {};
    fetchMock.mockImplementation((_url: string, init: RequestInit) => {
      fetchState.signal = init.signal as AbortSignal;
      return Promise.resolve({
        ...response(200),
        text: () => new Promise<string>(() => {}),
      });
    });
    const outcome = jest.fn();
    const pending = apiRequest('/api/locations/verify-business').catch(outcome);

    await jest.advanceTimersByTimeAsync(15000);

    expect(outcome).toHaveBeenCalledWith(
      expect.objectContaining({ status: 0, message: expect.stringContaining('zamanında') }),
    );
    expect(fetchState.signal?.aborted).toBe(true);
    await pending;
    expect(jest.getTimerCount()).toBe(0);
  });

  it('stops waiting for a response body when the caller cancels', async () => {
    jest.useFakeTimers();
    const caller = new AbortController();
    const fetchState: { signal?: AbortSignal } = {};
    fetchMock.mockImplementation((_url: string, init: RequestInit) => {
      fetchState.signal = init.signal as AbortSignal;
      return Promise.resolve({
        ...response(200),
        text: () => new Promise<string>(() => {}),
      });
    });
    const outcome = jest.fn();
    const pending = apiRequest('/api/locations/verify-business', {
      signal: caller.signal,
    }).catch(outcome);
    await jest.advanceTimersByTimeAsync(0);

    caller.abort();
    await jest.advanceTimersByTimeAsync(0);

    expect(outcome).toHaveBeenCalledWith(expect.objectContaining({ status: 0 }));
    expect(fetchState.signal?.aborted).toBe(true);
    await pending;
    expect(jest.getTimerCount()).toBe(0);
  });

  it('bounds a fetch implementation that does not respond to abort', async () => {
    jest.useFakeTimers();
    fetchMock.mockImplementation(() => new Promise<Response>(() => {}));
    const outcome = jest.fn();
    const pending = apiRequest('/api/locations/verify-business').catch(outcome);

    await jest.advanceTimersByTimeAsync(15000);

    expect(outcome).toHaveBeenCalledWith(
      expect.objectContaining({ status: 0, message: expect.stringContaining('zamanında') }),
    );
    await pending;
    expect(jest.getTimerCount()).toBe(0);
  });

  it('does not send a request whose caller has already cancelled', async () => {
    jest.useFakeTimers();
    const caller = new AbortController();
    caller.abort();

    await expect(
      apiRequest('/api/locations/verify-business', { signal: caller.signal }),
    ).rejects.toEqual(expect.objectContaining({ status: 0 }));

    expect(fetchMock).not.toHaveBeenCalled();
    expect(jest.getTimerCount()).toBe(0);
  });

  it('ignores a successful body that arrives after the deadline', async () => {
    jest.useFakeTimers();
    let resolveBody: (body: string) => void = () => {};
    fetchMock.mockResolvedValue({
      ...response(200, {}),
      text: () => new Promise<string>((resolve) => { resolveBody = resolve; }),
    });
    const success = jest.fn();
    const failure = jest.fn();
    const pending = apiRequest('/api/locations/verify-business').then(success, failure);
    await jest.advanceTimersByTimeAsync(15000);
    await pending;

    resolveBody(JSON.stringify({ verificationToken: 'late-token' }));
    await jest.advanceTimersByTimeAsync(0);

    expect(success).not.toHaveBeenCalled();
    expect(failure).toHaveBeenCalledTimes(1);
    expect(jest.getTimerCount()).toBe(0);
  });
});
