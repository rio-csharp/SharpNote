import type { Locale } from './translator';

export function formatDate(iso: string, locale: Locale): string {
  return new Intl.DateTimeFormat(locale === 'zh' ? 'zh-CN' : 'en-US', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
  }).format(new Date(iso));
}

export function formatRelativeDate(
  iso: string,
  locale: Locale,
  nowMs: number = Date.now(),
): string {
  const timestamp = Date.parse(iso);
  if (Number.isNaN(timestamp)) {
    return iso;
  }

  const diffSeconds = Math.round((timestamp - nowMs) / 1000);
  const absSeconds = Math.abs(diffSeconds);
  const lang = locale === 'zh' ? 'zh-CN' : 'en-US';

  if (absSeconds < 60) {
    return locale === 'zh' ? '刚刚' : 'just now';
  }

  const rtf = new Intl.RelativeTimeFormat(lang, { style: 'short', numeric: 'always' });
  const absMinutes = Math.round(absSeconds / 60);
  if (absMinutes < 60) {
    return rtf.format(Math.round(diffSeconds / 60), 'minute');
  }

  const absHours = Math.round(absMinutes / 60);
  if (absHours < 24) {
    return rtf.format(Math.round(diffSeconds / 3600), 'hour');
  }

  const absDays = Math.round(absHours / 24);
  if (absDays < 30) {
    return rtf.format(Math.round(diffSeconds / 86400), 'day');
  }

  const absMonths = Math.round(absDays / 30);
  if (absMonths < 12) {
    return rtf.format(Math.round(diffSeconds / (86400 * 30)), 'month');
  }

  return rtf.format(Math.round(diffSeconds / (86400 * 365)), 'year');
}
