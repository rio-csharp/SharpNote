import { inject } from '@angular/core';
import type { ResolveFn, Routes } from '@angular/router';
import { guestGuard } from '@core/auth/guest-guard';
import type { MessageKey } from '@core/i18n/translator';
import { Translator } from '@core/i18n/translator';

const title =
  (key: MessageKey): ResolveFn<string> =>
  () =>
    `${inject(Translator).t(key)} · SharpNote`;

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    data: { public: true },
    title: 'SharpNote',
    loadComponent: () => import('@features/home/home').then((module) => module.Home),
  },
  {
    path: 'login',
    canActivate: [guestGuard],
    data: { public: true },
    title: title('login.title'),
    loadComponent: () => import('@features/login/login').then((module) => module.Login),
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    data: { public: true },
    title: title('register.title'),
    loadComponent: () => import('@features/register/register').then((module) => module.Register),
  },
  { path: '**', redirectTo: '' },
];
