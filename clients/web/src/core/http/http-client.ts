import { sessionRefresher } from '../auth/session-refresher';
import { tokenStorage } from '../auth/token-storage';
import { isPublicPath } from '../routing/public-route';
import { HttpError } from './http-error';

const API_PATH = '/api/';
const DEFAULT_TIMEOUT_MS = 30_000;

export type RequestAuth = 'required' | 'optional' | 'none';

type ResponseMode = 'json' | 'text' | 'stream';

async function sendAnonymousFallback<T>(
  method: string,
  fullUrl: string,
  options?: RequestOptions,
  mode: ResponseMode = 'json',
): Promise<T> {
  const fallbackGeneration = tokenStorage.sessionGeneration();
  const result = await rawFetch<T>(
    method,
    fullUrl,
    options?.body,
    null,
    options?.headers,
    options?.signal,
    mode,
  );
  if (tokenStorage.sessionGeneration() !== fallbackGeneration) {
    throw new DOMException('Session ended', 'AbortError');
  }
  return result;
}

export type QueryParams = Record<string, string | number | boolean | undefined>;

export interface RequestOptions {
  params?: QueryParams;
  headers?: Record<string, string | undefined>;
  body?: unknown;
  signal?: AbortSignal;
  auth?: RequestAuth;
}

export type SessionExpiredHandler = (returnUrl: string) => void;

let onSessionExpired: SessionExpiredHandler | null = null;
let lastNotifiedGeneration: number | null = null;
let currentLocationReader: () => { pathname: string; url: string } = () => ({
  pathname: window.location.pathname,
  url: window.location.pathname + window.location.search,
});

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

async function rawFetch<T>(
  method: string,
  fullUrl: string,
  body: unknown,
  token: string | null,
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
  let text: string;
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
    text = await response.text();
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

  if (mode === 'text') {
    return text as T;
  }

  return (text.length === 0 ? undefined : parsed) as T;
}

async function renewSession(generation: number): Promise<string | null> {
  const token = await sessionRefresher.refresh();

  if (token === null && !tokenStorage.isAuthenticated() && lastNotifiedGeneration !== generation) {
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

  if (!path.startsWith(API_PATH) || auth === 'none') {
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

  const anonymousFallback = auth === 'optional';
  const generation = tokenStorage.sessionGeneration();
  const token = tokenStorage.accessToken();
  const hasRefresh = tokenStorage.refreshToken() !== null;
  const send = (value: string | null) =>
    rawFetch<T>(
      method,
      fullUrl,
      options?.body,
      value,
      options?.headers,
      options?.signal,
      mode,
    );

  let spent = false;
  let activeToken = token;
  let expectedGeneration = generation;

  if ((token !== null && tokenStorage.accessTokenNeedsRefresh()) || (token === null && hasRefresh)) {
    const renewed = await renewSession(generation);
    const endedAnonymously =
      anonymousFallback && renewed === null && !tokenStorage.isAuthenticated();

    if (tokenStorage.sessionGeneration() !== generation && !endedAnonymously) {
      throw new DOMException('Session ended', 'AbortError');
    }

    spent = true;
    expectedGeneration = tokenStorage.sessionGeneration();

    if (renewed === null && token === null && !anonymousFallback) {
      throw new HttpError(0, 'Network error', fullUrl, null);
    }
    activeToken = endedAnonymously ? null : (renewed ?? token);
  }

  try {
    const result = await send(activeToken);
    if (tokenStorage.sessionGeneration() !== expectedGeneration) {
      throw new DOMException('Session ended', 'AbortError');
    }
    return result;
  } catch (error) {
    const renewable =
      error instanceof HttpError &&
      error.status === 401 &&
      !spent &&
      tokenStorage.refreshToken() !== null;

    const currentGeneration = tokenStorage.sessionGeneration();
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
        return sendAnonymousFallback<T>(method, fullUrl, options, mode);
      }
      throw error;
    }

    const renewed = await renewSession(expectedGeneration);
    if (renewed !== null && tokenStorage.sessionGeneration() === expectedGeneration) {
      const replayed = await send(renewed);
      if (tokenStorage.sessionGeneration() !== expectedGeneration) {
        throw new DOMException('Session ended', 'AbortError');
      }
      return replayed;
    }

    if (anonymousFallback && renewed === null && !tokenStorage.isAuthenticated()) {
      return sendAnonymousFallback<T>(method, fullUrl, options, mode);
    }

    throw error;
  }
}

export const httpClient = {
  get<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('GET', url, options, 'json');
  },

  getText(url: string, options?: Omit<RequestOptions, 'body'>): Promise<string> {
    return request<string>('GET', url, options, 'text');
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
