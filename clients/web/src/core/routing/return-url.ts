export function safeDestination(raw: string | null): string {
  if (!raw?.startsWith('/') || raw.startsWith('//') || raw.includes('\\') || /[\r\n\t]/.test(raw)) {
    return '/';
  }

  const path = new URL(raw, window.location.origin).pathname;
  return /^\/(login|register)(\/|$)/i.test(path) || path.startsWith('//') ? '/' : raw;
}

export function authLink(path: '/login' | '/register', destination: string): string {
  return destination === '/' ? path : `${path}?returnUrl=${encodeURIComponent(destination)}`;
}
