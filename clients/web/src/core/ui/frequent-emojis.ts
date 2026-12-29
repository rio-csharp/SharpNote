const FREQUENT_STORAGE_KEY = 'sharpnote.frequentEmojis';
const MAX_FREQUENT_EMOJIS = 9;
const DEFAULT_FREQUENT_EMOJIS: readonly string[] = [
  '📝', '📘', '📖', '💡', '⚛️', '🚀', '🎨', '📌', '✅',
];

export function loadFrequentEmojis(): string[] {
  try {
    const raw = window.localStorage.getItem(FREQUENT_STORAGE_KEY);
    if (!raw) {
      return [...DEFAULT_FREQUENT_EMOJIS];
    }
    const parsed: unknown = JSON.parse(raw);
    if (!Array.isArray(parsed)) {
      return [...DEFAULT_FREQUENT_EMOJIS];
    }
    const valid = parsed.filter((item): item is string => typeof item === 'string' && item.trim().length > 0);
    if (valid.length === 0) {
      return [...DEFAULT_FREQUENT_EMOJIS];
    }
    const merged = [...valid];
    for (const fallback of DEFAULT_FREQUENT_EMOJIS) {
      if (merged.length >= MAX_FREQUENT_EMOJIS) {
        break;
      }
      if (!merged.includes(fallback)) {
        merged.push(fallback);
      }
    }
    return merged.slice(0, MAX_FREQUENT_EMOJIS);
  } catch {
    return [...DEFAULT_FREQUENT_EMOJIS];
  }
}

export function recordFrequentEmoji(emoji: string): string[] {
  const trimmed = emoji.trim();
  const current = loadFrequentEmojis();
  if (!trimmed) {
    return current;
  }
  const next = [trimmed, ...current.filter((item) => item !== trimmed)].slice(0, MAX_FREQUENT_EMOJIS);
  try {
    window.localStorage.setItem(FREQUENT_STORAGE_KEY, JSON.stringify(next));
  } catch {
    return next;
  }
  return next;
}
