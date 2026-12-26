import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { Link, useLocation, useNavigate } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { stripAccessCodeFromHash } from '@core/notebooks/access-code-storage';
import { authLink } from '@core/routing/return-url';
import { isPublicPath } from '@core/routing/public-route';
import { useThemeStore } from '@core/theme/theme-store';
import { handleMenuKeyDown } from './roving-focus';
import { useDismissibleMenu } from './use-dismissible-menu';

const GITHUB_REPO_URL = 'https://github.com/rio-csharp/SharpNote';

export interface HeaderControlsProps {
  hideAuthLinks?: boolean;
  showGithubLink?: boolean;
  variant?: 'header' | 'sidebar';
}

export function HeaderControls({
  hideAuthLinks = false,
  showGithubLink = false,
  variant = 'header',
}: HeaderControlsProps) {
  const { user, status } = useAuth();
  const isDark = useThemeStore((state) => state.isDark);
  const toggleTheme = useThemeStore((state) => state.toggle);
  const toggleLocale = useI18nStore((state) => state.toggle);
  const t = useTranslator();
  const location = useLocation();
  const navigate = useNavigate();

  const [menuOpen, setMenuOpen] = useState(false);
  const [logoutError, setLogoutError] = useState<string | null>(null);
  const [loggingOut, setLoggingOut] = useState(false);
  const accountMenuRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const menuListRef = useRef<HTMLDivElement>(null);
  const pendingFocusRef = useRef<'first' | 'last' | null>(null);

  const currentUrl = location.pathname + location.search + stripAccessCodeFromHash(location.hash);

  const closeMenu = useCallback((restoreFocus = false) => {
    pendingFocusRef.current = null;
    setMenuOpen(false);
    if (restoreFocus) {
      triggerRef.current?.focus();
    }
  }, []);

  useDismissibleMenu(
    menuOpen,
    () => closeMenu(Boolean(accountMenuRef.current?.contains(document.activeElement))),
    accountMenuRef,
  );

  function focusMenuItem(target: 'first' | 'last'): void {
    const items = menuListRef.current?.querySelectorAll<HTMLElement>(
      '[role="menuitem"]:not([disabled])',
    );
    if (!items || items.length === 0) {
      return;
    }
    (target === 'last' ? items[items.length - 1] : items[0])?.focus();
  }

  useEffect(() => {
    if (menuOpen && pendingFocusRef.current) {
      focusMenuItem(pendingFocusRef.current);
      pendingFocusRef.current = null;
    }
  }, [menuOpen]);

  function handleTriggerKeyDown(event: KeyboardEvent<HTMLButtonElement>): void {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const target = event.key === 'ArrowUp' ? 'last' : 'first';
      if (menuOpen) {
        focusMenuItem(target);
      } else {
        pendingFocusRef.current = target;
        setMenuOpen(true);
      }
    }
  }

  async function handleLogout(): Promise<void> {
    const leavingProtectedPage = !isPublicPath(location.pathname);

    setLogoutError(null);
    setLoggingOut(true);

    try {
      await sessionManager.logout();
      setMenuOpen(false);

      if (leavingProtectedPage) {
        void navigate('/login', { replace: true });
      }
    } catch (error) {
      setLogoutError(describeProblem(error, t).message);
    } finally {
      setLoggingOut(false);
    }
  }

  const isSidebar = variant === 'sidebar';

  const showAccount = status !== 'anonymous';
  const accountSection =
    status === 'unavailable' ? null : showAccount ? (
      <div ref={accountMenuRef} className={`relative ${isSidebar ? 'min-w-0 flex-1' : ''}`}>
        <button
          ref={triggerRef}
          className={`btn btn--text text-ink ${isSidebar ? 'w-full justify-start px-2' : 'max-w-40'}`}
          type="button"
          aria-haspopup="menu"
          aria-expanded={menuOpen}
          disabled={status === 'initializing'}
          onClick={() => setMenuOpen((open) => !open)}
          onKeyDown={handleTriggerKeyDown}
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
            ref={menuListRef}
            className={`menu-pop absolute z-30 min-w-36 overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md ${
              isSidebar ? 'bottom-full left-0 mb-1' : 'top-full right-0 mt-1'
            }`}
            role="menu"
            onKeyDown={(event) => handleMenuKeyDown(event, menuListRef, () => closeMenu(true))}
          >
            <Link
              className="btn btn--text w-full justify-start text-ink hover:bg-ink/8"
              to="/settings/profile"
              role="menuitem"
              onClick={() => setMenuOpen(false)}
            >
              {t('header.profile')}
            </Link>
            <Link
              className="btn btn--text w-full justify-start text-ink hover:bg-ink/8"
              to="/settings/tokens"
              role="menuitem"
              onClick={() => setMenuOpen(false)}
            >
              {t('header.tokens')}
            </Link>
            <button
              className="btn btn--text w-full justify-start bg-ink/4 text-ink hover:bg-ink/8"
              type="button"
              role="menuitem"
              disabled={loggingOut}
              onClick={() => void handleLogout()}
            >
              {t('header.signOut')}
            </button>
            {logoutError && (
              <div className="px-2 py-1.5 text-xs text-error" role="alert">
                <p>{logoutError}</p>
                <button
                  type="button"
                  className="btn btn--text mt-1 h-auto px-0 py-0 text-xs text-error underline"
                  disabled={loggingOut}
                  onClick={() => void handleLogout()}
                >
                  {t('notebooks.retry')}
                </button>
              </div>
            )}
          </div>
        )}
      </div>
    ) : (
      !hideAuthLinks && (
        <div className={`flex items-center gap-1 ${isSidebar ? 'min-w-0 flex-1' : ''}`}>
          <Link className="btn btn--text px-2 text-ink" to={authLink('/login', currentUrl)}>
            {t('header.signIn')}
          </Link>
          {!isSidebar && (
            <Link className="btn btn--tonal" to={authLink('/register', currentUrl)}>
              {t('header.signUp')}
            </Link>
          )}
        </div>
      )
    );

  const preferenceButtons = (
    <div className="flex shrink-0 items-center gap-0.5">
      {showGithubLink && (
        <a
          className="btn btn--icon h-8 w-8"
          href={GITHUB_REPO_URL}
          target="_blank"
          rel="noopener noreferrer"
          aria-label={t('header.github')}
          title={t('header.github')}
        >
          <svg className="h-4.5 w-4.5" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
            <path d="M12 2C6.477 2 2 6.484 2 12.017c0 4.425 2.865 8.18 6.839 9.504.5.092.682-.217.682-.483 0-.237-.008-.868-.013-1.703-2.782.605-3.369-1.343-3.369-1.343-.454-1.158-1.11-1.466-1.11-1.466-.908-.62.069-.608.069-.608 1.003.07 1.53 1.032 1.53 1.032.892 1.53 2.341 1.088 2.91.832.092-.647.35-1.088.636-1.338-2.22-.253-4.555-1.113-4.555-4.951 0-1.093.39-1.988 1.029-2.688-.103-.253-.446-1.272.098-2.65 0 0 .84-.27 2.75 1.026A9.564 9.564 0 0 1 12 6.844a9.59 9.59 0 0 1 2.504.337c1.909-1.296 2.747-1.027 2.747-1.027.546 1.379.202 2.398.1 2.651.64.7 1.028 1.595 1.028 2.688 0 3.848-2.339 4.695-4.566 4.943.359.309.678.92.678 1.855 0 1.338-.012 2.419-.012 2.747 0 .268.18.58.688.482A10.02 10.02 0 0 0 22 12.017C22 6.484 17.522 2 12 2Z" />
          </svg>
        </a>
      )}

      <button
        className="btn btn--icon h-8 w-8"
        type="button"
        onClick={toggleTheme}
        aria-label={t('header.theme')}
        aria-pressed={isDark}
      >
        <span className="relative block h-4.5 w-4.5">
          <svg
            className={`absolute inset-0 h-4.5 w-4.5 transition-[opacity,scale] duration-200 ${!isDark ? 'scale-75 opacity-0' : ''}`}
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
            className={`absolute inset-0 h-4.5 w-4.5 transition-[opacity,scale] duration-200 ${isDark ? 'scale-75 opacity-0' : ''}`}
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
        className={`btn btn--text ${isSidebar ? 'px-2 text-xs' : 'min-w-18'}`}
        type="button"
        onClick={toggleLocale}
        aria-label={`${t('header.language')}: ${t('language.switch')}`}
      >
        {t('language.switch')}
      </button>
    </div>
  );

  if (isSidebar) {
    return (
      <div className="flex w-full items-center justify-between gap-1">
        {accountSection}
        {preferenceButtons}
      </div>
    );
  }

  return (
    <div className="flex items-center gap-1 sm:gap-1.5">
      {preferenceButtons}
      {accountSection}
    </div>
  );
}
