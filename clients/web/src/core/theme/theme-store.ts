import { flushSync } from 'react-dom';
import { create } from 'zustand';

const STORAGE_KEY = 'sharpnote.theme';

function storedDark(): boolean | null {
  let value: string | null;

  try {
    value = localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }

  if (value === 'dark') {
    return true;
  }

  return value === 'light' ? false : null;
}

function rememberDark(dark: boolean): void {
  try {
    localStorage.setItem(STORAGE_KEY, dark ? 'dark' : 'light');
  } catch {
    // Storage can be blocked (private mode, denied cookies, full quota); the store stays
    // the source of truth for this session.
  }
}

function paintedTheme(): boolean | null {
  const theme = document.documentElement.dataset['theme'];

  if (theme === 'dark') {
    return true;
  }

  return theme === 'light' ? false : null;
}

function systemPrefersDark(): boolean {
  return globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false;
}

function applyPinnedTheme(dark: boolean, persist = true): void {
  document.documentElement.style.colorScheme = dark ? 'dark' : 'light';
  document.documentElement.dataset['theme'] = dark ? 'dark' : 'light';
  if (persist) {
    rememberDark(dark);
  }
}

function clearPinnedTheme(): void {
  document.documentElement.style.colorScheme = '';
  delete document.documentElement.dataset['theme'];
}

function initialDark(): boolean {
  return paintedTheme() ?? storedDark() ?? systemPrefersDark();
}

export interface ThemeState {
  isDark: boolean;
  toggle: () => void;
}

export const useThemeStore = create<ThemeState>((set, get) => {
  const stored = storedDark();
  const dark = initialDark();
  if (stored !== null) {
    applyPinnedTheme(stored, false);
  }

  return {
    isDark: dark,
    toggle: () => {
      const next = !get().isDark;
      const update = () => {
        flushSync(() => set({ isDark: next }));
        applyPinnedTheme(next);
      };

      const startTransition = document.startViewTransition?.bind(document);
      if (!startTransition || globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches) {
        update();
        return;
      }

      startTransition(update);
    },
  };
});

if (typeof window !== 'undefined') {
  window.addEventListener('storage', (event: StorageEvent) => {
    if (event.storageArea !== null && event.storageArea !== localStorage) {
      return;
    }

    if (event.key !== STORAGE_KEY && event.key !== null) {
      return;
    }

    const stored = storedDark();
    if (stored !== null) {
      applyPinnedTheme(stored, false);
      useThemeStore.setState({ isDark: stored });
    } else {
      clearPinnedTheme();
      useThemeStore.setState({ isDark: systemPrefersDark() });
    }
  });

  const mediaQuery = window.matchMedia?.('(prefers-color-scheme: dark)');
  mediaQuery?.addEventListener?.('change', (event: MediaQueryListEvent) => {
    if (storedDark() === null && !document.documentElement.dataset['theme']) {
      useThemeStore.setState({ isDark: event.matches });
    }
  });
}

export function resetThemeStoreForTest(): void {
  const stored = storedDark();
  const dark = initialDark();
  if (stored !== null) {
    applyPinnedTheme(stored, false);
  }
  useThemeStore.setState({ isDark: dark });
}
