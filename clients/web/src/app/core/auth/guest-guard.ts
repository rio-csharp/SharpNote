import { inject } from '@angular/core';
import type { CanActivateFn } from '@angular/router';
import { Router } from '@angular/router';
import { TokenStorage } from './token-storage';

export const guestGuard: CanActivateFn = () =>
  inject(TokenStorage).isAuthenticated() ? inject(Router).createUrlTree(['/']) : true;
