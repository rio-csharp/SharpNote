import { sessionRefresher } from '../auth/session-refresher';
import { tokenStorage } from '../auth/token-storage';
import { isPublicPath } from '../routing/public-route';
import { HttpError } from './http-error';

const API_PATH = '/api/';
const DEFAULT_TIMEOUT_MS = 30_000;
const ANONYMOUS_SUFFIXES = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/logout'];
const PUBLIC_NOTEBOOK_PREFIX = '/api/notebooks/public';
const BY_URL_NOTEBOOK_PREFIX = '/api/notebooks/by-url/';
const BY_URL_ACCESS_CODE_PATTERN = /^\/api\/notebooks\/by-url\/[^/]+\/[^/]+\/access-code$/;
const NOTEBOOK_TREE_PATTERN = /^\/api\/notebooks\/[^/]+\/tree$/;
const PAGE_BY_ID_PATTERN = /^\/api\/pages\/[^/]+(?:\/(?:blocks|markdown))?$/;

function isAnonymousRequest(method: string, path: string): boolean {
  return (
    ANONYMOUS_SUFFIXES.some((suffix) => path.endsWith(suffix)) ||
    path === PUBLIC_NOTEBOOK_PREFIX ||
    path.startsWith(`${PUBLIC_NOTEBOOK_PREFIX}/`) ||
    (method === 'POST' && BY_URL_ACCESS_CODE_PATTERN.test(path))
  );
}

function allowsAnonymousFallback(method: string, path: string): boolean {
  return (
    method === 'GET' &&
    (path.startsWith(BY_URL_NOTEBOOK_PREFIX) ||
      NOTEBOOK_TREE_PATTERN.test(path) ||
      PAGE_BY_ID_PATTERN.test(path))
  );
}

async function sendAnonymousFallback<T>(
  method: string,
  fullUrl: string,
  options?: RequestOptions,
  parseJson = true,
): Promise<T> {
  const fallbackGeneration = tokenStorage.sessionGeneration();
  const result = await rawFetch<T>(
    method,
    fullUrl,
    options?.body,
    null,
    options?.headers,
    options?.signal,
    parseJson,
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

function isAbortError(error: unknown): boolean {
  return (
    (error instanceof DOMException && error.name === 'AbortError') ||
    (error instanceof Error && error.name === 'AbortError')
  );
}

function withTimeout(callerSignal?: AbortSignal): { signal: AbortSignal; cleanup: () => void } {
  const controller = new AbortController();
  let timedOut = false;

  const onCallerAbort = () => {
    controller.abort(callerSignal?.reason);
  };

  if (callerSignal) {
    if (callerSignal.aborted) {
      controller.abort(callerSignal.reason);
      return { signal: controller.signal, cleanup: () => undefined };
    }
    callerSignal.addEventListener('abort', onCallerAbort, { once: true });
  }

  const timer = setTimeout(() => {
    timedOut = true;
    controller.abort(new DOMException('Request timed out', 'TimeoutError'));
  }, DEFAULT_TIMEOUT_MS);

  return {
    signal: controller.signal,
    cleanup: () => {
      clearTimeout(timer);
      callerSignal?.removeEventListener('abort', onCallerAbort);
    },
    get didTimeout() {
      return timedOut;
    },
  } as { signal: AbortSignal; cleanup: () => void };
}

async function rawFetch<T>(
  method: string,
  fullUrl: string,
  body: unknown,
  token: string | null,
  extraHeaders?: Record<string, string | undefined>,
  callerSignal?: AbortSignal,
  parseJson = true,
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
  if (hasBody) {
    headers['Content-Type'] = 'application/json';
  }

  const { signal, cleanup } = withTimeout(callerSignal);
  let response: Response;
  let text: string;

  try {
    response = await fetch(fullUrl, {
      method,
      headers,
      body: hasBody ? JSON.stringify(body) : undefined,
      signal,
    });
    text = await response.text();
  } catch (error) {
    if (isAbortError(error) && callerSignal?.aborted) {
      throw error;
    }

    throw new HttpError(0, 'Network error', fullUrl, null);
  } finally {
    cleanup();
  }

  let parsed: unknown = null;

  if (text.length > 0 && (parseJson || !response.ok)) {
    try {
      parsed = JSON.parse(text) as unknown;
    } catch {
      parsed = text;
    }
  }

  if (!response.ok) {
    throw new HttpError(response.status, response.statusText, fullUrl, parsed);
  }

  if (!parseJson) {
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
  parseJson = true,
): Promise<T> {
  const fullUrl = buildUrl(url, options?.params);
  const path = fullUrl.replace(/[?#].*$/, '');

  if (!path.startsWith(API_PATH) || isAnonymousRequest(method, path)) {
    return rawFetch<T>(
      method,
      fullUrl,
      options?.body,
      null,
      options?.headers,
      options?.signal,
      parseJson,
    );
  }

  const anonymousFallback = allowsAnonymousFallback(method, path);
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
      parseJson,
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
        return sendAnonymousFallback<T>(method, fullUrl, options, parseJson);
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
      return sendAnonymousFallback<T>(method, fullUrl, options, parseJson);
    }

    throw error;
  }
}

export const httpClient = {
  get<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('GET', url, options, true);
  },

  getText(url: string, options?: Omit<RequestOptions, 'body'>): Promise<string> {
    return request<string>('GET', url, options, false);
  },

  post<T>(url: string, body?: unknown, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('POST', url, { ...options, body });
  },

  put<T>(url: string, body?: unknown, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('PUT', url, { ...options, body });
  },

  delete<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('DELETE', url, options);
  },
};
