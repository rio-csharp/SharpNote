import { inject } from '@angular/core';
import type { CanActivateFn } from '@angular/router';
import { Router } from '@angular/router';
import { TokenStorage } from './token-storage';

export const authGuard: CanActivateFn = (_route, state) => {
  const tokens = inject(TokenStorage);

  return tokens.isAuthenticated()
    ? true
    : inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};
