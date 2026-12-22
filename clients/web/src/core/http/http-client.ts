import type { AuthStatus } from '../auth/auth-store';
import { isPublicPath } from '../routing/public-route';
import { HttpError } from './http-error';

const API_PATH = '/api/';
const DEFAULT_TIMEOUT_MS = 30_000;

export type RequestAuth = 'required' | 'optional' | 'none';

type ResponseMode = 'json' | 'text' | 'blob' | 'stream';

export type QueryParams = Record<string, string | number | boolean | undefined>;

export interface RequestOptions {
  params?: QueryParams;
  headers?: Record<string, string | undefined>;
  body?: unknown;
  signal?: AbortSignal;
  auth?: RequestAuth;
}

export interface AuthTransportCallbacks {
  prepareRequest(): string | null;
  getGeneration(): number;
  hasRefreshSession(): boolean;
  needsRefresh(): boolean;
  getStatus(): AuthStatus;
  refresh(rejectedAccessToken?: string | null): Promise<string | null>;
}

export type SessionExpiredHandler = (returnUrl: string) => void;

let authCallbacks: AuthTransportCallbacks | null = null;
let onSessionExpired: SessionExpiredHandler | null = null;
let lastNotifiedGeneration: number | null = null;
let currentLocationReader: () => { pathname: string; url: string } = () => ({
  pathname: window.location.pathname,
  url: window.location.pathname + window.location.search,
});

export function configureAuthTransport(callbacks: AuthTransportCallbacks | null): void {
  authCallbacks = callbacks;
  lastNotifiedGeneration = null;
}

export function setSessionExpiredHandler(handler: SessionExpiredHandler | null): void {
  onSessionExpired = handler;
  lastNotifiedGeneration = null;
}

export function setLocationReaderForTest(
  reader: (() => { pathname: string; url: string }) | null,
): void {
  currentLocationReader =
    reader ??
    (() => ({
      pathname: window.location.pathname,
      url: window.location.pathname + window.location.search,
    }));
}

function buildUrl(url: string, params?: QueryParams): string {
  if (!params) {
    return url;
  }

  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined) {
      search.set(key, String(value));
    }
  }

  const query = search.toString();
  if (!query) {
    return url;
  }

  return url.includes('?') ? `${url}&${query}` : `${url}?${query}`;
}

export function isAbortError(error: unknown): boolean {
  return (
    (error instanceof DOMException && error.name === 'AbortError') ||
    (error instanceof Error && error.name === 'AbortError')
  );
}

function isTokenExpiredError(error: unknown): boolean {
  if (!(error instanceof HttpError) || error.status !== 401) {
    return false;
  }

  const body = error.body as { code?: unknown } | null;
  return body?.code === 'token_expired';
}

function withTimeout(callerSignal?: AbortSignal): {
  signal: AbortSignal;
  clearTimer: () => void;
  cleanup: () => void;
} {
  const controller = new AbortController();

  const onCallerAbort = () => {
    controller.abort(callerSignal?.reason);
  };

  if (callerSignal) {
    if (callerSignal.aborted) {
      controller.abort(callerSignal.reason);
      return {
        signal: controller.signal,
        clearTimer: () => undefined,
        cleanup: () => undefined,
      };
    }
    callerSignal.addEventListener('abort', onCallerAbort, { once: true });
  }

  const timer = setTimeout(() => {
    controller.abort(new DOMException('Request timed out', 'TimeoutError'));
  }, DEFAULT_TIMEOUT_MS);

  return {
    signal: controller.signal,
    clearTimer: () => {
      clearTimeout(timer);
    },
    cleanup: () => {
      clearTimeout(timer);
      callerSignal?.removeEventListener('abort', onCallerAbort);
    },
  };
}

export async function rawFetch<T>(
  method: string,
  fullUrl: string,
  body?: unknown,
  token: string | null = null,
  extraHeaders?: Record<string, string | undefined>,
  callerSignal?: AbortSignal,
  mode: ResponseMode = 'json',
): Promise<T> {
  const headers: Record<string, string> = {};

  if (extraHeaders) {
    for (const [key, value] of Object.entries(extraHeaders)) {
      if (value !== undefined) {
        headers[key] = value;
      }
    }
  }

  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }

  const hasBody = body !== undefined && body !== null;
  const isFormData = typeof FormData !== 'undefined' && body instanceof FormData;
  if (hasBody && !isFormData) {
    headers['Content-Type'] = 'application/json';
  }

  const timeout = withTimeout(callerSignal);
  let response: Response;
  let text = '';
  let blob: Blob | null = null;
  let keepAbortForwarding = false;

  try {
    response = await fetch(fullUrl, {
      method,
      headers,
      body: hasBody ? (isFormData ? body : JSON.stringify(body)) : undefined,
      signal: timeout.signal,
    });
    if (mode === 'stream' && response.ok) {
      timeout.clearTimer();
      keepAbortForwarding = true;
      return response as T;
    }
    if (mode === 'blob' && response.ok) {
      blob = await response.blob();
    } else {
      text = await response.text();
    }
  } catch (error) {
    if (isAbortError(error) && callerSignal?.aborted) {
      throw error;
    }

    throw new HttpError(0, 'Network error', fullUrl, null);
  } finally {
    if (!keepAbortForwarding) {
      timeout.cleanup();
    }
  }

  let parsed: unknown = null;

  if (text.length > 0 && (mode === 'json' || !response.ok)) {
    try {
      parsed = JSON.parse(text) as unknown;
    } catch {
      parsed = text;
    }
  }

  if (!response.ok) {
    throw new HttpError(response.status, response.statusText, fullUrl, parsed);
  }

  if (mode === 'blob') {
    return blob as T;
  }

  if (mode === 'text') {
    return text as T;
  }

  return (text.length === 0 ? undefined : parsed) as T;
}

async function sendAnonymousFallback<T>(
  method: string,
  fullUrl: string,
  callbacks: AuthTransportCallbacks,
  options?: RequestOptions,
  mode: ResponseMode = 'json',
): Promise<T> {
  const fallbackGeneration = callbacks.getGeneration();
  const result = await rawFetch<T>(
    method,
    fullUrl,
    options?.body,
    null,
    options?.headers,
    options?.signal,
    mode,
  );
  if (callbacks.getGeneration() !== fallbackGeneration) {
    throw new DOMException('Session ended', 'AbortError');
  }
  return result;
}

async function renewSession(
  callbacks: AuthTransportCallbacks,
  generation: number,
  rejectedAccessToken?: string | null,
): Promise<string | null> {
  const token = await callbacks.refresh(rejectedAccessToken);

  if (
    token === null &&
    callbacks.getStatus() === 'anonymous' &&
    lastNotifiedGeneration !== generation
  ) {
    const location = currentLocationReader();
    if (!isPublicPath(location.pathname)) {
      lastNotifiedGeneration = generation;
      onSessionExpired?.(location.url);
    }
  }

  return token;
}

async function request<T>(
  method: string,
  url: string,
  options?: RequestOptions,
  mode: ResponseMode = 'json',
): Promise<T> {
  const fullUrl = buildUrl(url, options?.params);
  const path = fullUrl.replace(/[?#].*$/, '');
  const auth = options?.auth ?? 'required';

  if (!path.startsWith(API_PATH) || auth === 'none' || authCallbacks === null) {
    return rawFetch<T>(
      method,
      fullUrl,
      options?.body,
      null,
      options?.headers,
      options?.signal,
      mode,
    );
  }

  const callbacks = authCallbacks;
  const anonymousFallback = auth === 'optional';
  const generation = callbacks.getGeneration();
  const token = callbacks.prepareRequest();
  if (callbacks.getStatus() === 'unavailable') {
    if (anonymousFallback)
      return sendAnonymousFallback<T>(method, fullUrl, callbacks, options, mode);
    throw new DOMException('Sign-in unavailable', 'AbortError');
  }
  if (callbacks.getGeneration() !== generation)
    throw new DOMException('Session changed', 'AbortError');
  const hasRefresh = callbacks.hasRefreshSession();
  const send = (value: string | null) =>
    rawFetch<T>(method, fullUrl, options?.body, value, options?.headers, options?.signal, mode);

  let spent = false;
  let activeToken = token;
  let expectedGeneration = generation;

  if ((token !== null && callbacks.needsRefresh()) || (token === null && hasRefresh)) {
    const renewed = await renewSession(callbacks, generation);
    const endedAnonymously =
      anonymousFallback && renewed === null && !callbacks.hasRefreshSession();

    if (callbacks.getGeneration() !== generation && !endedAnonymously) {
      throw new DOMException('Session ended', 'AbortError');
    }

    spent = true;
    expectedGeneration = callbacks.getGeneration();

    if (renewed === null && token === null && !anonymousFallback) {
      throw new HttpError(0, 'Network error', fullUrl, null);
    }
    activeToken = endedAnonymously ? null : (renewed ?? token);
  }

  try {
    const result = await send(activeToken);
    if (callbacks.getGeneration() !== expectedGeneration) {
      throw new DOMException('Session ended', 'AbortError');
    }
    return result;
  } catch (error) {
    const isIdempotent = method === 'GET' || method === 'HEAD' || method === 'OPTIONS';
    const renewable =
      isTokenExpiredError(error) && !spent && callbacks.hasRefreshSession() && isIdempotent;

    const currentGeneration = callbacks.getGeneration();
    const canFallback =
      anonymousFallback &&
      error instanceof HttpError &&
      error.status === 401 &&
      activeToken !== null;

    if (currentGeneration !== expectedGeneration) {
      throw new DOMException('Session ended', 'AbortError');
    }

    if (!renewable) {
      if (canFallback) {
        return sendAnonymousFallback<T>(method, fullUrl, callbacks, options, mode);
      }
      throw error;
    }

    const renewed = await renewSession(callbacks, expectedGeneration, activeToken);
    if (renewed !== null && callbacks.getGeneration() === expectedGeneration) {
      const replayed = await send(renewed);
      if (callbacks.getGeneration() !== expectedGeneration) {
        throw new DOMException('Session ended', 'AbortError');
      }
      return replayed;
    }

    if (anonymousFallback && renewed === null && !callbacks.hasRefreshSession()) {
      return sendAnonymousFallback<T>(method, fullUrl, callbacks, options, mode);
    }

    throw error;
  }
}

export const rawHttpClient = {
  post<T>(url: string, body?: unknown): Promise<T> {
    return rawFetch<T>('POST', url, body, null);
  },
};

export const httpClient = {
  get<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('GET', url, options, 'json');
  },

  getText(url: string, options?: Omit<RequestOptions, 'body'>): Promise<string> {
    return request<string>('GET', url, options, 'text');
  },

  getBlob(url: string, options?: Omit<RequestOptions, 'body'>): Promise<Blob> {
    return request<Blob>('GET', url, options, 'blob');
  },

  post<T>(url: string, body?: unknown, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('POST', url, { ...options, body }, 'json');
  },

  postStream(
    url: string,
    body?: unknown,
    options?: Omit<RequestOptions, 'body'>,
  ): Promise<Response> {
    return request<Response>('POST', url, { ...options, body }, 'stream');
  },

  put<T>(url: string, body?: unknown, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('PUT', url, { ...options, body }, 'json');
  },

  delete<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('DELETE', url, options, 'json');
  },
};
