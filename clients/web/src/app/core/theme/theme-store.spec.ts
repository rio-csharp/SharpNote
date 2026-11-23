import { TestBed } from '@angular/core/testing';
import { ThemeStore } from './theme-store';

function denyStorage(method: 'getItem' | 'setItem'): void {
  vi.spyOn(Storage.prototype, method).mockImplementation(() => {
    throw new DOMException('storage is blocked', 'SecurityError');
  });
}

describe('ThemeStore', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    document.documentElement.style.colorScheme = '';
    delete document.documentElement.dataset['theme'];
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('flips the color-scheme that resolves the theme tokens', () => {
    const theme = TestBed.inject(ThemeStore);
    const startedDark = theme.isDark();

    theme.toggle();
    TestBed.tick();

    expect(theme.isDark()).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
  });

  it('remembers the choice', () => {
    const theme = TestBed.inject(ThemeStore);
    const nowDark = theme.isDark();

    theme.toggle();
    TestBed.tick();

    expect(localStorage.getItem('sharpnote.theme')).toBe(nowDark ? 'light' : 'dark');
  });

  it('keeps toggling in memory when storage refuses writes', () => {
    denyStorage('setItem');
    const theme = TestBed.inject(ThemeStore);
    const startedDark = theme.isDark();

    expect(() => theme.toggle()).not.toThrow();
    TestBed.tick();

    expect(theme.isDark()).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
    expect(document.documentElement.dataset['theme']).toBe(startedDark ? 'light' : 'dark');
  });

  it('starts from the in-memory theme when the stored choice cannot be read', () => {
    denyStorage('getItem');
    const theme = TestBed.inject(ThemeStore);
    const startedDark = theme.isDark();

    theme.toggle();
    TestBed.tick();

    expect(theme.isDark()).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
  });
});
