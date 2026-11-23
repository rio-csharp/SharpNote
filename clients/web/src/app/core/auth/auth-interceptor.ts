import { HttpErrorResponse, type HttpInterceptorFn, type HttpRequest } from '@angular/common/http';
import { inject, Injector } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, map, type Observable, switchMap, throwError } from 'rxjs';
import { isPublicRoute } from '../routing/public-route';
import { SessionRefresher } from './session-refresher';
import { TokenStorage } from './token-storage';

const API_PATH = '/api/';
// The endpoints that establish or end a session speak for nobody: sending a bearer token with one
// would let a session that is being replaced renew itself, and revoking a rotation nobody could
// store would answer its own rejection by renewing again.
const ANONYMOUS_SUFFIXES = ['/auth/login', '/auth/register', '/auth/refresh', '/auth/logout'];

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const path = request.url.replace(/[?#].*$/, '');

  if (!path.startsWith(API_PATH) || ANONYMOUS_SUFFIXES.some((suffix) => path.endsWith(suffix))) {
    return next(request);
  }

  const tokens = inject(TokenStorage);
  const router = inject(Router);
  // Resolved lazily: SessionRefresher depends on HttpClient, which would otherwise be circular.
  const injector = inject(Injector);
  // The session this request belongs to: its answer is never borrowed from another one.
  const generation = tokens.sessionGeneration();
  const token = tokens.accessToken();

  const send = (value: string | null) => next(value ? withToken(request, value) : request);
  const renew = () => renewSession(injector, tokens, router);
  // Set when the renewal made before sending produced nothing: the rejection that may follow has
  // already spent this request's one exchange.
  let spent = false;

  const sendFresh =
    token !== null && tokens.accessTokenNeedsRefresh()
      ? // Renew before sending instead of spending a round trip on a request that can only 401.
        renew().pipe(
          switchMap((renewed) => {
            if (tokens.sessionGeneration() !== generation) {
              // The visitor signed in as somebody else, or out: this request belongs to neither.
              return throwError(() => abandoned(request));
            }

            spent = renewed === null;

            return send(renewed ?? token);
          }),
        )
      : send(token);

  return sendFresh.pipe(
    catchError((error: unknown) => {
      const renewable =
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !spent &&
        // A request that failed under a session the visitor has left is not retried on behalf of
        // the one that replaced it.
        tokens.sessionGeneration() === generation &&
        tokens.refreshToken() !== null;

      if (!renewable) {
        return throwError(() => error);
      }

      return renew().pipe(
        switchMap((renewed) =>
          renewed !== null && tokens.sessionGeneration() === generation
            ? send(renewed)
            : throwError(() => error),
        ),
      );
    }),
  );
};

/** Resolves to the access token of the session, or null when renewal produced none. */
function renewSession(
  injector: Injector,
  tokens: TokenStorage,
  router: Router,
): Observable<string | null> {
  return from(injector.get(SessionRefresher).refresh()).pipe(
    map((token) => {
      // Renewal can fail without ending the session (the network, or a server having a bad
      // minute); only a session that is really gone sends the visitor to the login page.
      if (token === null && !tokens.isAuthenticated() && !isPublicRoute(router)) {
        void router.navigate(['/login'], {
          queryParams: { returnUrl: router.url, reason: 'expired' },
        });
      }

      return token;
    }),
  );
}

function withToken(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

/** The request outlived its session, so no token may speak for it: nothing is sent. */
function abandoned(request: HttpRequest<unknown>): HttpErrorResponse {
  return new HttpErrorResponse({ status: 0, statusText: 'Session ended', url: request.url });
}
