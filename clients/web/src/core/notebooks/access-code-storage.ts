const PREFIX = 'sharpnote.accessCode:';
const CROCKFORD_ALPHABET = /^[0123456789ABCDEFGHJKMNPQRSTVWXYZ]{16}$/;

const memoryStore = new Map<string, string>();
const pendingCandidates = new Map<string, string>();
let codeRevision = 0;

function storageKey(userName: string, slug: string): string {
  return `${PREFIX}${userName.trim().toLowerCase()}/${slug.trim().toLowerCase()}`;
}

export function normalizeAccessCode(raw: string | null | undefined): string {
  if (!raw) {
    return '';
  }

  let out = '';
  for (const ch of raw) {
    if (ch === '-' || ch === ' ' || ch === '\t') {
      continue;
    }
    const code = ch.charCodeAt(0);
    out += code >= 97 && code <= 122 ? String.fromCharCode(code - 32) : ch;
  }
  return out;
}

export function isWellFormedAccessCode(canonical: string): boolean {
  return CROCKFORD_ALPHABET.test(canonical);
}

export function formatAccessCode(canonical: string): string {
  return canonical.replace(/(.{4})(?=.)/g, '$1-');
}

export function buildShareLink(userName: string, slug: string, code: string): string {
  const canonical = normalizeAccessCode(code);
  const display = isWellFormedAccessCode(canonical) ? formatAccessCode(canonical) : code.trim();
  return `${window.location.origin}/n/${encodeURIComponent(userName)}/${encodeURIComponent(slug)}#code=${display}`;
}

export function extractHashAccessCode(hash: string): { code: string | null; cleanedHash: string } {
  if (!hash?.startsWith('#')) {
    return { code: null, cleanedHash: hash };
  }

  const raw = hash.slice(1);
  if (!raw) {
    return { code: null, cleanedHash: '' };
  }

  const segments = raw.split('&');
  let found: string | null = null;
  const kept: string[] = [];

  for (const segment of segments) {
    if (segment.toLowerCase().startsWith('code=')) {
      if (found === null) {
        const value = segment.slice(5);
        try {
          found = decodeURIComponent(value);
        } catch {
          found = value;
        }
      }
      continue;
    }
    kept.push(segment);
  }

  return {
    code: found,
    cleanedHash: kept.length > 0 ? `#${kept.join('&')}` : '',
  };
}

export function stripAccessCodeFromHash(hash: string): string {
  return extractHashAccessCode(hash).cleanedHash;
}

export function captureAccessCodeFromLocation(): void {
  const { code, cleanedHash } = extractHashAccessCode(window.location.hash);
  if (code === null) {
    return;
  }

  const match = /^\/n\/([^/]+)\/([^/]+)/i.exec(window.location.pathname);
  if (match) {
    try {
      const userName = decodeURIComponent(match[1]!);
      const slug = decodeURIComponent(match[2]!);
      pendingCandidates.set(storageKey(userName, slug), code);
    } catch {
      // Ignore malformed path encoding.
    }
  }

  const nextUrl = `${window.location.pathname}${window.location.search}${cleanedHash}`;
  try {
    window.history.replaceState(window.history.state, '', nextUrl);
  } catch {
    // Ignore history API restrictions.
  }
}

export function peekPendingAccessCode(userName: string, slug: string): string | null {
  return pendingCandidates.get(storageKey(userName, slug)) ?? null;
}

export function takePendingAccessCode(userName: string, slug: string): string | null {
  const key = storageKey(userName, slug);
  const value = pendingCandidates.get(key) ?? null;
  pendingCandidates.delete(key);
  return value;
}

export function clearPendingAccessCode(userName: string, slug: string): void {
  pendingCandidates.delete(storageKey(userName, slug));
}

export function getAccessCodeRevision(): number {
  return codeRevision;
}

export const accessCodeStorage = {
  get(userName: string, slug: string): string | null {
    const key = storageKey(userName, slug);
    try {
      const value = sessionStorage.getItem(key);
      if (value !== null) {
        return value;
      }
    } catch {
      // Fall back to tab memory when sessionStorage is blocked.
    }
    return memoryStore.get(key) ?? null;
  },

  set(userName: string, slug: string, rawCode: string): void {
    const key = storageKey(userName, slug);
    const canonical = normalizeAccessCode(rawCode);
    if (!canonical) {
      return;
    }

    memoryStore.set(key, canonical);
    codeRevision += 1;

    try {
      sessionStorage.setItem(key, canonical);
    } catch {
      // Keep the code in tab memory for this page lifetime only.
    }
  },

  clear(userName: string, slug: string): void {
    const key = storageKey(userName, slug);
    memoryStore.delete(key);
    pendingCandidates.delete(key);
    codeRevision += 1;

    try {
      sessionStorage.removeItem(key);
    } catch {
      // Ignore storage errors on cleanup.
    }
  },
};
