import { TestBed } from '@angular/core/testing';
import { Translator } from './translator';

function denyStorage(method: 'getItem' | 'setItem'): void {
  vi.spyOn(Storage.prototype, method).mockImplementation(() => {
    throw new DOMException('storage is blocked', 'SecurityError');
  });
}

describe('Translator', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    document.documentElement.lang = 'en';
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to english and marks the document language', () => {
    const i18n = TestBed.inject(Translator);

    expect(i18n.locale()).toBe('en');
    expect(document.documentElement.lang).toBe('en');
  });

  it('remembers the choice and marks the document language', () => {
    const i18n = TestBed.inject(Translator);

    i18n.use('zh');

    expect(localStorage.getItem('sharpnote.locale')).toBe('zh');
    expect(document.documentElement.lang).toBe('zh');
    expect(i18n.t('header.signIn')).toBe('登录');
  });

  it('still switches language and updates the document language when storage refuses writes', () => {
    denyStorage('setItem');
    const i18n = TestBed.inject(Translator);

    expect(() => i18n.toggle()).not.toThrow();

    expect(i18n.locale()).toBe('zh');
    expect(document.documentElement.lang).toBe('zh');
    expect(i18n.t('header.signIn')).toBe('登录');
  });

  it('falls back to english when the stored choice cannot be read', () => {
    denyStorage('getItem');
    const i18n = TestBed.inject(Translator);

    expect(i18n.locale()).toBe('en');
    expect(document.documentElement.lang).toBe('en');
    expect(i18n.t('header.signIn')).toBe('Sign in');
  });
});
