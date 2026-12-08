import { sessionRefresher } from '../auth/session-refresher';
import { tokenStorage } from '../auth/token-storage';
import { isPublicPath } from '../routing/public-route';
import { HttpError } from './http-error';

const API_PATH = '/api/';
// The endpoints that establish or end a session speak for nobody: sending a bearer token with one
// would let a session that is being replaced renew itself, and revoking a rotation nobody could
// store would answer its own rejection by renewing again.
const ANONYMOUS_SUFFIXES = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/logout'];

export type QueryParams = Record<string, string | number | boolean | undefined>;

export interface RequestOptions {
  params?: QueryParams;
  body?: unknown;
  signal?: AbortSignal;
}

export type SessionExpiredHandler = (returnUrl: string) => void;

let onSessionExpired: SessionExpiredHandler | null = null;
let currentLocationReader: () => { pathname: string; url: string } = () => ({
  pathname: window.location.pathname,
  url: window.location.pathname + window.location.search,
});

export function setSessionExpiredHandler(handler: SessionExpiredHandler | null): void {
  onSessionExpired = handler;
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

async function rawFetch<T>(
  method: string,
  fullUrl: string,
  body: unknown,
  token: string | null,
  signal?: AbortSignal,
): Promise<T> {
  const headers: Record<string, string> = {};

  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }

  const hasBody = body !== undefined && body !== null;
  if (hasBody) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await fetch(fullUrl, {
      method,
      headers,
      body: hasBody ? JSON.stringify(body) : undefined,
      signal,
    });
  } catch (error) {
    if (isAbortError(error)) {
      throw error;
    }

    throw new HttpError(0, 'Network error', fullUrl, null);
  }

  const text = await response.text();
  let parsed: unknown = null;

  if (text.length > 0) {
    try {
      parsed = JSON.parse(text) as unknown;
    } catch {
      parsed = text;
    }
  }

  if (!response.ok) {
    throw new HttpError(response.status, response.statusText, fullUrl, parsed);
  }

  return (text.length === 0 ? undefined : parsed) as T;
}

async function renewSession(): Promise<string | null> {
  const token = await sessionRefresher.refresh();

  if (token === null && !tokenStorage.isAuthenticated()) {
    const location = currentLocationReader();
    if (!isPublicPath(location.pathname)) {
      onSessionExpired?.(location.url);
    }
  }

  return token;
}

async function request<T>(method: string, url: string, options?: RequestOptions): Promise<T> {
  const fullUrl = buildUrl(url, options?.params);
  const path = fullUrl.replace(/[?#].*$/, '');

  if (!path.startsWith(API_PATH) || ANONYMOUS_SUFFIXES.some((suffix) => path.endsWith(suffix))) {
    return rawFetch<T>(method, fullUrl, options?.body, null, options?.signal);
  }

  const generation = tokenStorage.sessionGeneration();
  const token = tokenStorage.accessToken();
  const send = (value: string | null) =>
    rawFetch<T>(method, fullUrl, options?.body, value, options?.signal);

  let spent = false;
  let activeToken = token;

  if (token !== null && tokenStorage.accessTokenNeedsRefresh()) {
    const renewed = await renewSession();
    if (tokenStorage.sessionGeneration() !== generation) {
      throw new HttpError(0, 'Session ended', fullUrl, null);
    }

    spent = renewed === null;
    activeToken = renewed ?? token;
  }

  try {
    return await send(activeToken);
  } catch (error) {
    const renewable =
      error instanceof HttpError &&
      error.status === 401 &&
      !spent &&
      tokenStorage.sessionGeneration() === generation &&
      tokenStorage.refreshToken() !== null;

    if (!renewable) {
      throw error;
    }

    const renewed = await renewSession();
    if (renewed !== null && tokenStorage.sessionGeneration() === generation) {
      return send(renewed);
    }

    throw error;
  }
}

export const httpClient = {
  get<T>(url: string, options?: Omit<RequestOptions, 'body'>): Promise<T> {
    return request<T>('GET', url, options);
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
