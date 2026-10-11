import { demoHeaders, demoSessionHeader, ensureDemoVisit, expireDemoVisit, isolatedDemoEnabled } from '@/services/demo/demo-visit';

import { apiConfig } from './api-config';

const apiRequestTimeoutMilliseconds = 15000;

type QueryValue = boolean | number | string | null | undefined;

export type ApiRequestOptions = Omit<RequestInit, 'body' | 'headers'> & {
  accessToken?: string;
  body?: unknown;
  headers?: Record<string, string>;
  query?: Record<string, QueryValue>;
};

export type ApiFieldErrors = Readonly<Record<string, readonly string[]>>;

export type ApiErrorPayload = {
  detail?: string;
  errorCode?: string;
  message?: string;
  status?: number;
  title?: string;
  traceId?: string;
  type?: string;
  instance?: string;
  errors?: ApiFieldErrors;
};

export class ApiError extends Error {
  public readonly errorCode: string | null;
  public readonly fieldErrors: ApiFieldErrors;
  public readonly traceId: string | null;

  constructor(
    public readonly status: number,
    message: string,
    public readonly payload?: ApiErrorPayload,
    public readonly retryAfterMilliseconds: number | null = null,
  ) {
    super(message);
    this.name = 'ApiError';
    this.errorCode = getNonEmptyString(payload?.errorCode) ?? null;
    this.fieldErrors = normalizeFieldErrors(payload?.errors);
    this.traceId = getNonEmptyString(payload?.traceId) ?? null;
  }
}

function parseRetryAfter(value: string | null) {
  if (!value) return null;

  const seconds = Number(value);
  if (Number.isFinite(seconds) && seconds >= 0) {
    return Math.round(seconds * 1_000);
  }

  const date = Date.parse(value);
  return Number.isNaN(date) ? null : Math.max(0, date - Date.now());
}

function getNonEmptyString(value: unknown) {
  if (typeof value !== 'string') return undefined;
  const normalized = value.trim();
  return normalized || undefined;
}

function normalizeFieldErrors(value: unknown): ApiFieldErrors {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return {};
  }

  return Object.fromEntries(
    Object.entries(value).flatMap(([field, messages]) => {
      const normalizedMessages = (Array.isArray(messages) ? messages : [messages])
        .map(getNonEmptyString)
        .filter((message): message is string => Boolean(message));
      return normalizedMessages.length ? [[field, normalizedMessages] as const] : [];
    }),
  );
}

function toErrorPayload(value: unknown): ApiErrorPayload | undefined {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return undefined;
  }

  const source = value as Record<string, unknown>;
  const errors = normalizeFieldErrors(source.errors);
  return {
    detail: getNonEmptyString(source.detail),
    errorCode: getNonEmptyString(source.errorCode),
    errors: Object.keys(errors).length ? errors : undefined,
    instance: getNonEmptyString(source.instance),
    message: getNonEmptyString(source.message),
    status: typeof source.status === 'number' ? source.status : undefined,
    title: getNonEmptyString(source.title),
    traceId: getNonEmptyString(source.traceId),
    type: getNonEmptyString(source.type),
  };
}

function getFirstFieldError(errors?: ApiFieldErrors) {
  for (const messages of Object.values(errors ?? {})) {
    const firstMessage = messages[0];
    if (firstMessage) return firstMessage;
  }
  return undefined;
}

export function getApiFieldValidationErrors(error: unknown, fieldName: string) {
  if (!(error instanceof ApiError)) return [];

  const normalizedFieldName = fieldName.trim().toLocaleLowerCase('en-US');
  if (!normalizedFieldName) return [];

  const matchingEntry = Object.entries(error.fieldErrors).find(
    ([candidate]) => candidate.toLocaleLowerCase('en-US') === normalizedFieldName,
  );
  return matchingEntry?.[1] ?? [];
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
  const mediaType = contentType?.split(';', 1)[0]?.trim().toLocaleLowerCase('en-US');
  if (mediaType === 'application/json' || mediaType?.endsWith('+json')) {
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
  if (isolatedDemoEnabled) await ensureDemoVisit();
  const {
    accessToken,
    body,
    headers: customHeaders,
    query,
    signal: externalSignal,
    ...requestInit
  } = options;
  const headers = new Headers(customHeaders);
  for (const [name, value] of Object.entries(demoHeaders())) headers.set(name, value);
  const controller = new AbortController();
  let rejectAborted: (reason: unknown) => void = () => {};
  const aborted = new Promise<never>((_resolve, reject) => {
    rejectAborted = reject;
  });
  const rejectOnAbort = () =>
    rejectAborted(controller.signal.reason ?? new Error('Request aborted.'));
  controller.signal.addEventListener('abort', rejectOnAbort, { once: true });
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

  try {
    const { response, payload } = await Promise.race([
      (async () => {
        if (controller.signal.aborted) {
          throw controller.signal.reason ?? new Error('Request aborted.');
        }
        const response = await fetch(createUrl(path, query), {
          ...requestInit,
          body: body === undefined ? undefined : JSON.stringify(body),
          credentials: 'include',
          headers,
          signal: controller.signal,
        });
        const payload = await parseResponse(response);
        return { response, payload };
      })(),
      aborted,
    ]);

    if (!response.ok) {
      const errorPayload = toErrorPayload(payload);
      if (errorPayload?.errorCode === 'demo-visit-required') expireDemoVisit(headers.get(demoSessionHeader));
      const message =
        errorPayload?.detail ??
        errorPayload?.message ??
        getFirstFieldError(errorPayload?.errors) ??
        errorPayload?.title ??
        getNonEmptyString(payload) ??
        `İstek başarısız oldu (${response.status}).`;

      throw new ApiError(
        response.status,
        message,
        errorPayload,
        parseRetryAfter(response.headers.get('retry-after')),
      );
    }

    return payload as T;
  } catch (error) {
    if (error instanceof ApiError) {
      throw error;
    }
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
    controller.signal.removeEventListener('abort', rejectOnAbort);
  }
}
