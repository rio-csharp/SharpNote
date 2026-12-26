import { useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';

export interface CopyTitleButtonProps {
  title: string;
  icon?: string | null;
  iconClassName?: string;
  className?: string;
}

export function CopyTitleButton({
  title,
  icon,
  iconClassName = 'shrink-0 text-sm leading-none',
  className = '',
}: CopyTitleButtonProps) {
  const t = useTranslator();
  const [feedback, setFeedback] = useState<{ title: string; status: 'copied' | 'failed' } | null>(
    null,
  );
  const timerRef = useRef<number | null>(null);

  const activeStatus = feedback?.title === title ? feedback.status : null;

  useEffect(() => {
    return () => {
      if (timerRef.current !== null) {
        window.clearTimeout(timerRef.current);
      }
    };
  }, []);

  function scheduleClear(): void {
    if (timerRef.current !== null) {
      window.clearTimeout(timerRef.current);
    }
    timerRef.current = window.setTimeout(() => {
      setFeedback(null);
      timerRef.current = null;
    }, 1500);
  }

  async function handleCopy(): Promise<void> {
    if (!navigator.clipboard?.writeText) {
      setFeedback({ title, status: 'failed' });
      scheduleClear();
      return;
    }
    try {
      await navigator.clipboard.writeText(title);
      setFeedback({ title, status: 'copied' });
      scheduleClear();
    } catch {
      setFeedback({ title, status: 'failed' });
      scheduleClear();
    }
  }

  const label =
    activeStatus === 'copied'
      ? t('pages.titleCopied')
      : activeStatus === 'failed'
        ? t('pages.copyTitleFailed')
        : `${title} — ${t('pages.copyTitle')}`;

  return (
    <button
      type="button"
      onClick={() => void handleCopy()}
      title={label}
      aria-label={label}
      className={className}
    >
      {icon && (
        <span className={iconClassName} aria-hidden="true">
          {icon}
        </span>
      )}
      <span className="min-w-0 truncate">{title}</span>
      {activeStatus === 'copied' && (
        <svg
          className="h-3.5 w-3.5 shrink-0 text-primary"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth={2.2}
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
        >
          <path d="M20 6 9 17l-5-5" />
        </svg>
      )}
      {activeStatus === 'failed' && (
        <span className="shrink-0 text-xs font-normal text-error" role="status">
          {t('pages.copyTitleFailed')}
        </span>
      )}
    </button>
  );
}
