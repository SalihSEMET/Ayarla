import { apiConfig } from './api-config';

const apiRequestTimeoutMilliseconds = 15000;

type QueryValue = boolean | number | string | null | undefined;

export type ApiRequestOptions = Omit<RequestInit, 'body' | 'headers'> & {
  accessToken?: string;
  body?: unknown;
  headers?: Record<string, string>;
  query?: Record<string, QueryValue>;
};

type ErrorPayload = {
  message?: string;
  title?: string;
  errors?: Record<string, string[]>;
};

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly payload?: ErrorPayload,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

function createUrl(path: string, query?: Record<string, QueryValue>) {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`;
  const url = new URL(`${apiConfig.baseUrl}${normalizedPath}`);

  Object.entries(query ?? {}).forEach(([key, value]) => {
    if (value !== undefined && value !== null && value !== '') {
      url.searchParams.set(key, String(value));
    }
  });

  return url.toString();
}

async function parseResponse(response: Response) {
  const rawBody = await response.text();
  if (!rawBody) {
    return undefined;
  }

  const contentType = response.headers.get('content-type');
  if (contentType?.includes('application/json')) {
    try {
      return JSON.parse(rawBody) as unknown;
    } catch {
      return rawBody;
    }
  }

  return rawBody;
}

export async function apiRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<T> {
  const {
    accessToken,
    body,
    headers: customHeaders,
    query,
    signal: externalSignal,
    ...requestInit
  } = options;
  const headers = new Headers(customHeaders);
  const controller = new AbortController();
  let timedOut = false;
  const abortFromCaller = () => controller.abort(externalSignal?.reason);
  const timeout = setTimeout(() => {
    timedOut = true;
    controller.abort();
  }, apiRequestTimeoutMilliseconds);

  if (externalSignal?.aborted) {
    abortFromCaller();
  } else {
    externalSignal?.addEventListener('abort', abortFromCaller, { once: true });
  }
  headers.set('Accept', 'application/json');

  if (body !== undefined) {
    headers.set('Content-Type', 'application/json');
  }
  if (accessToken) {
    headers.set('Authorization', `Bearer ${accessToken}`);
  }

  let response: Response;
  try {
    response = await fetch(createUrl(path, query), {
      ...requestInit,
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'include',
      headers,
      signal: controller.signal,
    });
  } catch (error) {
    if (timedOut) {
      throw new ApiError(
        0,
        'Sunucu zamanında yanıt vermedi. API servisinin çalıştığını kontrol edip tekrar dene.',
      );
    }

    throw new ApiError(
      0,
      'Sunucuya ulaşılamadı. İnternet bağlantını ve API adresini kontrol et.',
      { message: error instanceof Error ? error.message : undefined },
    );
  } finally {
    clearTimeout(timeout);
    externalSignal?.removeEventListener('abort', abortFromCaller);
  }

  const payload = await parseResponse(response);
  if (!response.ok) {
    const errorPayload =
      typeof payload === 'object' && payload !== null
        ? (payload as ErrorPayload)
        : undefined;
    const message =
      errorPayload?.message ??
      errorPayload?.title ??
      (typeof payload === 'string' ? payload : undefined) ??
      `İstek başarısız oldu (${response.status}).`;

    throw new ApiError(response.status, message, errorPayload);
  }

  return payload as T;
}
