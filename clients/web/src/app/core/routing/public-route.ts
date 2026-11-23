import type { ActivatedRouteSnapshot } from '@angular/router';
import type { Router } from '@angular/router';

/**
 * Routes opt out of session-recovery redirects with `data: { public: true }`.
 * Anything without it is treated as requiring a session.
 */
export function isPublicRoute(router: Router): boolean {
  let route: ActivatedRouteSnapshot | null = router.routerState.snapshot.root;

  while (route) {
    if (route.data['public'] === true) {
      return true;
    }

    route = route.firstChild;
  }

  return false;
}
