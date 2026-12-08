import { resetThemeStoreForTest, useThemeStore } from './theme-store';

function denyStorage(method: 'getItem' | 'setItem'): void {
  vi.spyOn(Storage.prototype, method).mockImplementation(() => {
    throw new DOMException('storage is blocked', 'SecurityError');
  });
}

describe('useThemeStore', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.style.colorScheme = '';
    delete document.documentElement.dataset['theme'];
    resetThemeStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('flips the color-scheme that resolves the theme tokens', () => {
    const startedDark = useThemeStore.getState().isDark;

    useThemeStore.getState().toggle();

    expect(useThemeStore.getState().isDark).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
  });

  it('remembers the choice', () => {
    const nowDark = useThemeStore.getState().isDark;

    useThemeStore.getState().toggle();

    expect(localStorage.getItem('sharpnote.theme')).toBe(nowDark ? 'light' : 'dark');
  });

  it('keeps toggling in memory when storage refuses writes', () => {
    denyStorage('setItem');
    resetThemeStoreForTest();
    const startedDark = useThemeStore.getState().isDark;

    expect(() => useThemeStore.getState().toggle()).not.toThrow();

    expect(useThemeStore.getState().isDark).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
    expect(document.documentElement.dataset['theme']).toBe(startedDark ? 'light' : 'dark');
  });

  it('starts from the in-memory theme when the stored choice cannot be read', () => {
    denyStorage('getItem');
    resetThemeStoreForTest();
    const startedDark = useThemeStore.getState().isDark;

    useThemeStore.getState().toggle();

    expect(useThemeStore.getState().isDark).toBe(!startedDark);
    expect(document.documentElement.style.colorScheme).toBe(startedDark ? 'light' : 'dark');
  });
});
