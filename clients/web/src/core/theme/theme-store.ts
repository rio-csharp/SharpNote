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
  // index.html pins the first paint before React boots; adopting that decision means the
  // store and the page can never disagree about which theme is showing.
  const theme = document.documentElement.dataset['theme'];

  if (theme === 'dark') {
    return true;
  }

  return theme === 'light' ? false : null;
}

function systemPrefersDark(): boolean {
  return globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false;
}

function applyTheme(dark: boolean, persist = true): void {
  document.documentElement.style.colorScheme = dark ? 'dark' : 'light';
  document.documentElement.dataset['theme'] = dark ? 'dark' : 'light';
  if (persist) {
    rememberDark(dark);
  }
}

function initialDark(): boolean {
  return paintedTheme() ?? storedDark() ?? systemPrefersDark();
}

export interface ThemeState {
  isDark: boolean;
  toggle: () => void;
}

export const useThemeStore = create<ThemeState>((set, get) => {
  const dark = initialDark();
  applyTheme(dark, false);

  return {
    isDark: dark,
    toggle: () => {
      const next = !get().isDark;
      const update = () => {
        flushSync(() => set({ isDark: next }));
        applyTheme(next);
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

    const next = storedDark() ?? systemPrefersDark();
    applyTheme(next, false);
    useThemeStore.setState({ isDark: next });
  });
}

export function resetThemeStoreForTest(): void {
  const dark = initialDark();
  applyTheme(dark, false);
  useThemeStore.setState({ isDark: dark });
}
