export const SESSION_STORAGE_KEY = 'sharpnote.session';

export interface StoredSessionRecord {
  sessionId: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
}

export type SessionReadResult =
  | { kind: 'ok'; record: StoredSessionRecord | null }
  | { kind: 'malformed' }
  | { kind: 'unavailable' };

export function isRecordExpired(record: StoredSessionRecord, now = Date.now()): boolean {
  const expiresAt = Date.parse(record.refreshTokenExpiresAtUtc);
  return Number.isNaN(expiresAt) || expiresAt <= now;
}

export function sameStoredRecord(
  left: StoredSessionRecord | null,
  right: StoredSessionRecord | null,
): boolean {
  if (left === null || right === null) {
    return left === right;
  }

  return (
    left.sessionId === right.sessionId &&
    left.refreshToken === right.refreshToken &&
    left.refreshTokenExpiresAtUtc === right.refreshTokenExpiresAtUtc
  );
}

function parseRecord(raw: string): StoredSessionRecord | null {
  try {
    const parsed = JSON.parse(raw) as Partial<StoredSessionRecord> | null;
    if (
      parsed &&
      typeof parsed.sessionId === 'string' &&
      parsed.sessionId.length > 0 &&
      typeof parsed.refreshToken === 'string' &&
      parsed.refreshToken.length > 0 &&
      typeof parsed.refreshTokenExpiresAtUtc === 'string' &&
      parsed.refreshTokenExpiresAtUtc.length > 0 &&
      !Number.isNaN(Date.parse(parsed.refreshTokenExpiresAtUtc))
    ) {
      return {
        sessionId: parsed.sessionId,
        refreshToken: parsed.refreshToken,
        refreshTokenExpiresAtUtc: parsed.refreshTokenExpiresAtUtc,
      };
    }
  } catch {
    return null;
  }

  return null;
}

export const sessionStorage = {
  read(): SessionReadResult {
    let raw: string | null;
    try {
      raw = localStorage.getItem(SESSION_STORAGE_KEY);
    } catch {
      return { kind: 'unavailable' };
    }

    if (raw === null) {
      return { kind: 'ok', record: null };
    }

    const record = parseRecord(raw);
    return record === null ? { kind: 'malformed' } : { kind: 'ok', record };
  },

  canWrite(): boolean {
    const key = SESSION_STORAGE_KEY + '.probe';
    try {
      localStorage.setItem(key, '1');
      localStorage.removeItem(key);
      return true;
    } catch {
      return false;
    }
  },

  replace(record: StoredSessionRecord): boolean {
    try {
      localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(record));
      return true;
    } catch {
      return false;
    }
  },

  clear(): boolean {
    try {
      localStorage.removeItem(SESSION_STORAGE_KEY);
      return true;
    } catch {
      return false;
    }
  },

  subscribe(listener: () => void): () => void {
    if (typeof window === 'undefined') {
      return () => undefined;
    }

    const onStorage = (event: StorageEvent) => {
      if (event.key !== null && event.key !== SESSION_STORAGE_KEY) {
        return;
      }

      try {
        if (event.storageArea !== null && event.storageArea !== localStorage) {
          return;
        }
      } catch {
        listener();
        return;
      }

      listener();
    };

    window.addEventListener('storage', onStorage);
    return () => window.removeEventListener('storage', onStorage);
  },
};
