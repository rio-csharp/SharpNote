const PREFIX = 'sharpnote.accessCode:';

function storageKey(userName: string, slug: string): string {
  return `${PREFIX}${userName.trim().toLowerCase()}/${slug.trim().toLowerCase()}`;
}

export const accessCodeStorage = {
  get(userName: string, slug: string): string | null {
    try {
      return sessionStorage.getItem(storageKey(userName, slug));
    } catch {
      return null;
    }
  },

  set(userName: string, slug: string, code: string): void {
    try {
      sessionStorage.setItem(storageKey(userName, slug), code);
    } catch {
      // Storage may be unavailable in restricted contexts; in-memory state still works.
    }
  },

  clear(userName: string, slug: string): void {
    try {
      sessionStorage.removeItem(storageKey(userName, slug));
    } catch {
      // Ignore storage errors on cleanup.
    }
  },
};
