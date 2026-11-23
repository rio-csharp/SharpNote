import { NgOptimizedImage } from '@angular/common';
import { Component, computed, inject, signal, viewChild } from '@angular/core';
import type { ElementRef } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthStore } from '@core/auth/auth-store';
import { Translator } from '@core/i18n/translator';
import { isPublicRoute } from '@core/routing/public-route';
import { ThemeStore } from '@core/theme/theme-store';

@Component({
  selector: 'app-root',
  imports: [NgOptimizedImage, RouterLink, RouterOutlet],
  templateUrl: './app.html',
  host: {
    '(document:click)': 'onDocumentClick($event)',
    '(document:keydown.escape)': 'closeMenu()',
  },
})
export class App {
  private readonly auth = inject(AuthStore);
  protected readonly router = inject(Router);
  protected readonly theme = inject(ThemeStore);
  protected readonly i18n = inject(Translator);

  protected readonly user = this.auth.user;
  protected readonly menuOpen = signal(false);

  private readonly accountMenu = viewChild<ElementRef<HTMLElement>>('accountMenu');

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );

  protected readonly isGuestPage = computed(() => {
    const path = this.url();

    return path.startsWith('/login') || path.startsWith('/register');
  });

  constructor() {
    if (this.auth.isAuthenticated()) {
      void this.auth.refreshProfile();
    }
  }

  protected toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  protected closeMenu(): void {
    this.menuOpen.set(false);
  }

  /** A menu that outlives the click elsewhere on the page covers what the visitor is reading. */
  protected onDocumentClick(event: MouseEvent): void {
    if (!this.menuOpen()) {
      return;
    }

    const menu = this.accountMenu()?.nativeElement;

    if (menu && event.target instanceof Node && !menu.contains(event.target)) {
      this.closeMenu();
    }
  }

  protected async logout(): Promise<void> {
    const leavingProtectedPage = !isPublicRoute(this.router);

    this.closeMenu();

    // The session is gone before the first await, so revoking it on the server cannot hold the
    // visitor on the page they are leaving.
    void this.auth.logout();

    if (leavingProtectedPage) {
      await this.router.navigate(['/login']);
    }
  }
}
