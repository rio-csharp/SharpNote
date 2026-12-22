import { useState, type FormEvent } from 'react';
import { Link, useLocation } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { useTranslator } from '@core/i18n/translator';
import {
  normalizeAccessCode,
  stripAccessCodeFromHash,
} from '@core/notebooks/access-code-storage';
import { notebookApi, type NotebookRead } from '@core/notebooks/notebook-api';

export interface AccessCodeGateProps {
  userName: string;
  notebookSlug: string;
  onUnlocked: (code: string | null, notebook: NotebookRead) => void;
}

export function AccessCodeGate({ userName, notebookSlug, onUnlocked }: AccessCodeGateProps) {
  const t = useTranslator();
  const { isAuthenticated } = useAuth();
  const location = useLocation();

  const [code, setCode] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const returnUrl = location.pathname + location.search + stripAccessCodeFromHash(location.hash);

  async function handleSubmit(event: FormEvent<HTMLFormElement>): Promise<void> {
    event.preventDefault();
    const canonical = normalizeAccessCode(code);
    if (!canonical || submitting) {
      return;
    }

    setSubmitting(true);
    setErrorMessage(null);

    try {
      const response = await notebookApi.getByUrl(userName, notebookSlug, canonical);
      onUnlocked(response.accessKind === 'access-code' ? canonical : null, response);
    } catch (error) {
      if (error instanceof HttpError && error.status === 404) {
        setErrorMessage(t('pages.gateInvalid'));
      } else {
        setErrorMessage(describeProblem(error, t).message);
      }
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-12">
      <div className="rounded-3xl border border-line-strong/40 bg-card/85 p-6 shadow-md backdrop-blur-md">
        <div className="flex items-center gap-3">
          <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-primary/14 text-primary">
            <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <rect x="4" y="11" width="16" height="10" rx="2" />
              <path d="M8 11V7a4 4 0 0 1 8 0v4" />
            </svg>
          </span>
          <div className="min-w-0">
            <h1 className="text-lg font-semibold tracking-tight text-ink">
              {t('pages.gateTitle')}
            </h1>
            <p className="truncate font-mono text-xs text-muted">
              {userName}/{notebookSlug}
            </p>
          </div>
        </div>

        <p className="mt-3 text-sm text-muted">{t('pages.gateDescription')}</p>

        <form className="mt-5 flex flex-col gap-3" onSubmit={(event) => void handleSubmit(event)}>
          <div className="flex flex-col gap-1.5">
            <label htmlFor="notebook-access-code" className="text-xs font-medium text-muted">
              {t('pages.gateCodeLabel')}
            </label>
            <input
              id="notebook-access-code"
              className="text-input font-mono"
              autoComplete="off"
              autoFocus
              value={code}
              onChange={(event) => setCode(event.target.value)}
              placeholder={t('pages.gateCodePlaceholder')}
              disabled={submitting}
            />
          </div>

          {errorMessage && (
            <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
              {errorMessage}
            </p>
          )}

          <button className="btn btn--filled w-full" type="submit" disabled={submitting || !code.trim()}>
            {submitting ? t('pages.gateSubmitting') : t('pages.gateSubmit')}
          </button>
        </form>

        <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-t border-ink/8 pt-4 text-xs">
          <Link className="text-muted transition-colors hover:text-ink" to="/">
            ← {t('pages.backToNotebooks')}
          </Link>
          {!isAuthenticated && (
            <Link
              className="font-medium text-primary hover:underline"
              to={`/login?returnUrl=${encodeURIComponent(returnUrl)}`}
            >
              {t('pages.gateSignIn')}
            </Link>
          )}
        </div>
      </div>
    </div>
  );
}
