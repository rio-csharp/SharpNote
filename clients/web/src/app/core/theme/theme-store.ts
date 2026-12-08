import { Service, signal } from '@angular/core';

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
    // Storage can be blocked (private mode, denied cookies, full quota); the signal is the
    // source of truth for this session, so dropping the write only costs the preference.
  }
}

function paintedTheme(): boolean | null {
  // index.html pins the first paint before Angular boots; adopting that decision means the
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

function applyTheme(dark: boolean): void {
  document.documentElement.style.colorScheme = dark ? 'dark' : 'light';
  document.documentElement.dataset['theme'] = dark ? 'dark' : 'light';
  rememberDark(dark);
}

@Service()
export class ThemeStore {
  private readonly darkState = signal(paintedTheme() ?? storedDark() ?? systemPrefersDark());

  readonly isDark = this.darkState.asReadonly();

  constructor() {
    applyTheme(this.darkState());
  }

  toggle(): void {
    const next = !this.darkState();
    const update = () => {
      this.darkState.set(next);
      applyTheme(next);
    };

    const startTransition = document.startViewTransition?.bind(document);
    if (!startTransition || globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches) {
      update();
      return;
    }

    startTransition(update);
  }
}
