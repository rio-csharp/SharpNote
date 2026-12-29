import { useEffect, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';

export function CopyCodeButton({ code, compact = false }: { code: string; compact?: boolean }) {
  const t = useTranslator();
  const [copied, setCopied] = useState(false);
  const timerRef = useRef<number | null>(null);

  useEffect(() => {
    return () => {
      if (timerRef.current !== null) {
        window.clearTimeout(timerRef.current);
      }
    };
  }, []);

  async function handleCopy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      if (timerRef.current !== null) {
        window.clearTimeout(timerRef.current);
      }
      timerRef.current = window.setTimeout(() => {
        setCopied(false);
        timerRef.current = null;
      }, 1800);
    } catch {
      // Ignore clipboard permission errors in restricted contexts.
    }
  }

  const label = copied ? t('notebooks.copied') : t('editor.codeCopy');

  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      onClick={() => void handleCopy()}
      className={`cursor-pointer p-1 transition-colors hover:text-ink ${
        compact ? 'rounded hover:bg-ink/8' : 'rounded-md hover:bg-ink/6'
      } ${copied ? 'text-primary' : 'text-muted'}`}
    >
      {copied ? (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.6"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5"
        >
          <path d="m3.25 8.5 3 3 6.5-6.75" />
        </svg>
      ) : (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5"
        >
          <rect x="5.25" y="5.25" width="8" height="8" rx="1.25" />
          <path d="M10.75 5.25V3.5A1.25 1.25 0 0 0 9.5 2.25h-6A1.25 1.25 0 0 0 2.25 3.5v6A1.25 1.25 0 0 0 3.5 10.75h1.75" />
        </svg>
      )}
    </button>
  );
}
