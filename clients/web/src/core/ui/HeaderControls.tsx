import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router';
import { authStore, useAuth } from '@core/auth/auth-store';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { authLink } from '@core/routing/return-url';
import { isPublicPath } from '@core/routing/public-route';
import { useThemeStore } from '@core/theme/theme-store';
import { handleMenuKeyDown } from './roving-focus';
import { useDismissibleMenu } from './use-dismissible-menu';

export interface HeaderControlsProps {
  hideAuthLinks?: boolean;
  variant?: 'header' | 'sidebar';
}

export function HeaderControls({ hideAuthLinks = false, variant = 'header' }: HeaderControlsProps) {
  const { user, isAuthenticated } = useAuth();
  const isDark = useThemeStore((state) => state.isDark);
  const toggleTheme = useThemeStore((state) => state.toggle);
  const toggleLocale = useI18nStore((state) => state.toggle);
  const t = useTranslator();
  const location = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [menuOpen, setMenuOpen] = useState(false);
  const accountMenuRef = useRef<HTMLDivElement>(null);
  const menuListRef = useRef<HTMLDivElement>(null);

  const currentUrl = location.pathname + location.search + location.hash;

  useDismissibleMenu(menuOpen, () => setMenuOpen(false), accountMenuRef);

  function handleLogout(): void {
    const leavingProtectedPage = !isPublicPath(location.pathname);

    setMenuOpen(false);
    queryClient.clear();
    void authStore.logout();

    if (leavingProtectedPage) {
      void navigate('/login', { replace: true });
    }
  }

  const isSidebar = variant === 'sidebar';

  const accountSection = isAuthenticated ? (
    <div ref={accountMenuRef} className={`relative ${isSidebar ? 'min-w-0 flex-1' : ''}`}>
      <button
        className={`btn btn--text text-ink ${isSidebar ? 'w-full justify-start px-2' : 'max-w-40'}`}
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
          ref={menuListRef}
          className={`menu-pop absolute z-30 min-w-36 overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md ${
            isSidebar ? 'bottom-full left-0 mb-1' : 'top-full right-0 mt-1'
          }`}
          role="menu"
          onKeyDown={(event) => handleMenuKeyDown(event, menuListRef, () => setMenuOpen(false))}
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
            onClick={handleLogout}
          >
            {t('header.signOut')}
          </button>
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
