import { useCallback } from 'react';
import { create } from 'zustand';
import en from './locales/en.json';
import zh from './locales/zh.json';

export type Locale = 'en' | 'zh';
export type MessageKey = keyof typeof en;
export type TranslateFn = (key: MessageKey, params?: Record<string, string | number>) => string;

const CATALOGS: Readonly<Record<Locale, Readonly<Record<MessageKey, string>>>> = { en, zh };

const STORAGE_KEY = 'sharpnote.locale';

function storedLocale(): Locale {
  let value: string | null;

  try {
    value = localStorage.getItem(STORAGE_KEY);
  } catch {
    return 'en';
  }

  return value === 'zh' ? 'zh' : 'en';
}

function rememberLocale(locale: Locale): void {
  try {
    localStorage.setItem(STORAGE_KEY, locale);
  } catch {
    // Storage can be blocked (private mode, denied cookies, full quota); the store already
    // holds the choice for this session, so the language keeps working without it.
  }
}

function applyDocumentLanguage(locale: Locale): void {
  document.documentElement.lang = locale;
}

export function formatMessage(
  locale: Locale,
  key: MessageKey,
  params?: Record<string, string | number>,
): string {
  const text = CATALOGS[locale][key];

  if (!params) {
    return text;
  }

  return Object.entries(params).reduce(
    (result, [name, value]) => result.replaceAll(`{${name}}`, String(value)),
    text,
  );
}

export interface I18nState {
  locale: Locale;
  use: (locale: Locale) => void;
  toggle: () => void;
}

export const useI18nStore = create<I18nState>((set, get) => {
  const initial = storedLocale();
  applyDocumentLanguage(initial);

  return {
    locale: initial,
    use: (locale: Locale) => {
      set({ locale });
      // Applied before the write so a blocked storage cannot leave the DOM behind the store.
      applyDocumentLanguage(locale);
      rememberLocale(locale);
    },
    toggle: () => {
      get().use(get().locale === 'zh' ? 'en' : 'zh');
    },
  };
});

export function translate(key: MessageKey, params?: Record<string, string | number>): string {
  return formatMessage(useI18nStore.getState().locale, key, params);
}

export function useTranslator(): TranslateFn {
  const locale = useI18nStore((state) => state.locale);
  return useCallback((key, params) => formatMessage(locale, key, params), [locale]);
}

export function resetI18nStoreForTest(): void {
  const initial = storedLocale();
  applyDocumentLanguage(initial);
  useI18nStore.setState({ locale: initial });
}
