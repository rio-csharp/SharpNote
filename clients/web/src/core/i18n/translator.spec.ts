import en from './locales/en.json';
import zh from './locales/zh.json';
import { resetI18nStoreForTest, translate, useI18nStore } from './translator';

function denyStorage(method: 'getItem' | 'setItem'): void {
  vi.spyOn(Storage.prototype, method).mockImplementation(() => {
    throw new DOMException('storage is blocked', 'SecurityError');
  });
}

describe('useI18nStore', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.lang = 'en';
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to english and marks the document language', () => {
    expect(useI18nStore.getState().locale).toBe('en');
    expect(document.documentElement.lang).toBe('en');
  });

  it('remembers the choice and marks the document language', () => {
    useI18nStore.getState().use('zh');

    expect(localStorage.getItem('sharpnote.locale')).toBe('zh');
    expect(document.documentElement.lang).toBe('zh');
    expect(translate('header.signIn')).toBe('登录');
  });

  it('still switches language and updates the document language when storage refuses writes', () => {
    denyStorage('setItem');
    resetI18nStoreForTest();

    expect(() => useI18nStore.getState().toggle()).not.toThrow();

    expect(useI18nStore.getState().locale).toBe('zh');
    expect(document.documentElement.lang).toBe('zh');
    expect(translate('header.signIn')).toBe('登录');
  });

  it('falls back to english when the stored choice cannot be read', () => {
    denyStorage('getItem');
    resetI18nStoreForTest();

    expect(useI18nStore.getState().locale).toBe('en');
    expect(document.documentElement.lang).toBe('en');
    expect(translate('header.signIn')).toBe('Sign in');
  });

  it('keeps en and zh locale catalogs in exact key parity', () => {
    expect(Object.keys(zh).sort()).toEqual(Object.keys(en).sort());
  });
});
