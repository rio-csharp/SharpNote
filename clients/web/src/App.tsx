import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { Link, Outlet, useLocation, useNavigate } from 'react-router';
import { useAuth, useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { setSessionExpiredHandler } from '@core/http/http-client';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { HeaderControls } from '@core/ui/HeaderControls';

export function App() {
  const { error, status, sessionId } = useAuth();
  const locale = useI18nStore((state) => state.locale);
  const t = useTranslator();
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const isGuestPage =
    location.pathname.startsWith('/login') || location.pathname.startsWith('/register');
  const isWorkspacePage = location.pathname.startsWith('/n/');

  useEffect(() => {
    const unsubscribe = useAuthStore.subscribe((next, previous) => {
      if (previous.sessionId !== next.sessionId) {
        queryClient.clear();
      }
    });
    void sessionManager.restore();
    return unsubscribe;
  }, [queryClient]);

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
    } else if (location.pathname.startsWith('/settings/tokens')) {
      document.title = `${t('tokens.title')} · SharpNote`;
    } else if (location.pathname.startsWith('/connect/authorize')) {
      document.title = `${t('oauth.title')} · SharpNote`;
    } else if (!location.pathname.startsWith('/n/')) {
      document.title = 'SharpNote';
    }
  }, [location.pathname, locale, t]);

  return (
    <div className="relative flex min-h-dvh flex-col">
      <div aria-hidden="true" className="page-aurora pointer-events-none fixed inset-0" />

      {!isWorkspacePage && (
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

          <div className="ml-auto">
            <HeaderControls
              key={sessionId}
              hideAuthLinks={isGuestPage}
              showGithubLink={location.pathname === '/'}
            />
          </div>
        </header>
      )}

      {(status === 'unavailable' || (error != null && status !== 'anonymous')) && (
        <div
          role="alert"
          className="flex items-center justify-center gap-3 bg-elevated p-3 text-sm"
        >
          <span>{t(status === 'unavailable' ? 'auth.unavailable' : 'auth.restoreFailed')}</span>
          <button
            className="btn btn--tonal"
            type="button"
            onClick={() => void sessionManager.restore()}
          >
            {t('notebooks.retry')}
          </button>
        </div>
      )}

      <main className="relative flex flex-1 flex-col">
        <Outlet />
      </main>
    </div>
  );
}
