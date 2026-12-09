import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { Link, Outlet, useLocation, useNavigate } from 'react-router';
import { authStore, useAuth } from '@core/auth/auth-store';
import { tokenStorage } from '@core/auth/token-storage';
import { setSessionExpiredHandler } from '@core/http/http-client';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { isPublicPath } from '@core/routing/public-route';
import { useThemeStore } from '@core/theme/theme-store';

export function App() {
  const { user, isAuthenticated } = useAuth();
  const isDark = useThemeStore((state) => state.isDark);
  const toggleTheme = useThemeStore((state) => state.toggle);
  const locale = useI18nStore((state) => state.locale);
  const toggleLocale = useI18nStore((state) => state.toggle);
  const t = useTranslator();
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [menuOpen, setMenuOpen] = useState(false);
  const accountMenuRef = useRef<HTMLDivElement>(null);
  const previousAuthRef = useRef<{ isAuthenticated: boolean; userId: string | null }>({
    isAuthenticated,
    userId: user?.id ?? null,
  });

  const currentUrl = location.pathname + location.search + location.hash;
  const isGuestPage =
    location.pathname.startsWith('/login') || location.pathname.startsWith('/register');

  useEffect(() => {
    if (tokenStorage.isAuthenticated()) {
      void authStore.refreshProfile();
    }
  }, []);

  useEffect(() => {
    const previous = previousAuthRef.current;
    const currentUserId = user?.id ?? null;

    if (previous.isAuthenticated && !isAuthenticated) {
      queryClient.clear();
    } else if (
      previous.userId !== null &&
      currentUserId !== null &&
      previous.userId !== currentUserId
    ) {
      queryClient.clear();
    } else if (!previous.isAuthenticated && isAuthenticated) {
      void queryClient.invalidateQueries();
    }

    previousAuthRef.current = { isAuthenticated, userId: currentUserId };
  }, [isAuthenticated, user?.id, queryClient]);

  useEffect(() => {
    setSessionExpiredHandler((returnUrl) => {
      void navigate(`/login?returnUrl=${encodeURIComponent(returnUrl)}&reason=expired`, {
        replace: true,
      });
    });

    return () => setSessionExpiredHandler(null);
  }, [navigate]);

  useEffect(() => {
    if (location.pathname.startsWith('/login')) {
      document.title = `${t('login.title')} · SharpNote`;
    } else if (location.pathname.startsWith('/register')) {
      document.title = `${t('register.title')} · SharpNote`;
    } else {
      document.title = 'SharpNote';
    }
  }, [location.pathname, locale, t]);

  useEffect(() => {
    if (!menuOpen) {
      return;
    }

    const onDocumentClick = (event: MouseEvent) => {
      const menu = accountMenuRef.current;
      if (menu && event.target instanceof Node && !menu.contains(event.target)) {
        setMenuOpen(false);
      }
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false);
      }
    };

    document.addEventListener('click', onDocumentClick);
    document.addEventListener('keydown', onKeyDown);

    return () => {
      document.removeEventListener('click', onDocumentClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [menuOpen]);

  function handleLogout(): void {
    const leavingProtectedPage = !isPublicPath(location.pathname);

    setMenuOpen(false);
    queryClient.clear();
    void authStore.logout();

    if (leavingProtectedPage) {
      void navigate('/login', { replace: true });
    }
  }

  return (
    <div className="relative flex min-h-dvh flex-col">
      <div aria-hidden="true" className="page-aurora pointer-events-none fixed inset-0" />

      <header className="relative z-20 flex items-center gap-2 px-3 py-3 sm:px-6 sm:py-4">
        <Link
          to="/"
          className="flex items-center gap-2 transition-opacity hover:opacity-85"
          aria-label="SharpNote"
        >
          <img src="/logo.svg" width={32} height={32} alt="" className="h-7 w-7" />
          <span className="hidden text-sm font-semibold tracking-tight text-ink sm:inline">
            SharpNote
          </span>
        </Link>

        <div className="ml-auto flex items-center gap-1 sm:gap-1.5">
          <button
            className="btn btn--icon"
            type="button"
            onClick={toggleTheme}
            aria-label={t('header.theme')}
            aria-pressed={isDark}
          >
            <span className="relative block h-5 w-5">
              <svg
                className={`absolute inset-0 h-5 w-5 transition-[opacity,scale] duration-200 ${!isDark ? 'scale-75 opacity-0' : ''}`}
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.7}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8Z" />
              </svg>
              <svg
                className={`absolute inset-0 h-5 w-5 transition-[opacity,scale] duration-200 ${isDark ? 'scale-75 opacity-0' : ''}`}
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.7}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <circle cx="12" cy="12" r="4" />
                <path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" />
              </svg>
            </span>
          </button>

          <button
            className="btn btn--text min-w-18"
            type="button"
            onClick={toggleLocale}
            aria-label={t('header.language')}
          >
            {t('language.switch')}
          </button>

          {isAuthenticated ? (
            <div ref={accountMenuRef} className="relative">
              <button
                className="btn btn--text max-w-40 text-ink"
                type="button"
                aria-haspopup="menu"
                aria-expanded={menuOpen}
                onClick={() => setMenuOpen((open) => !open)}
              >
                <span className="truncate">{user?.displayName ?? t('header.account')}</span>
                <svg
                  className={`h-4 w-4 shrink-0 transition-transform duration-150 ${menuOpen ? 'rotate-180' : ''}`}
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={2}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <path d="m6 9 6 6 6-6" />
                </svg>
              </button>

              {menuOpen && (
                <div
                  className="menu-pop absolute top-full right-0 z-30 mt-1 min-w-36 overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
                  role="menu"
                >
                  <button
                    className="btn btn--text w-full justify-start bg-ink/4 text-ink hover:bg-ink/8"
                    type="button"
                    role="menuitem"
                    onClick={handleLogout}
                  >
                    {t('header.signOut')}
                  </button>
                </div>
              )}
            </div>
          ) : (
            !isGuestPage && (
              <>
                <Link
                  className="btn btn--text text-ink"
                  to={`/login?returnUrl=${encodeURIComponent(currentUrl)}`}
                >
                  {t('header.signIn')}
                </Link>
                <Link className="btn btn--tonal" to="/register">
                  {t('header.signUp')}
                </Link>
              </>
            )
          )}
        </div>
      </header>

      <main className="relative flex flex-1 flex-col">
        <Outlet />
      </main>
    </div>
  );
}
