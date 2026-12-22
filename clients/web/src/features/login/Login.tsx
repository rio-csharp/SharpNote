import { useMutation } from '@tanstack/react-query';
import { useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import type { LoginRequest } from '@core/api';
import { sessionManager } from '@core/auth/session-manager';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { authLink, safeDestination } from '@core/routing/return-url';

export function Login() {
  const t = useTranslator();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const [identifier, setIdentifier] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [touched, setTouched] = useState({ identifier: false, password: false });

  const identifierRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);

  const expired = searchParams.get('reason') === 'expired';
  const destination = safeDestination(searchParams.get('returnUrl'));

  const mutation = useMutation({
    mutationFn: (request: LoginRequest) => sessionManager.login(request),
    onSuccess: (saved) => {
      if (saved) {
        void navigate(destination, { replace: true });
      }
    },
  });

  const trimmedIdentifier = identifier.trim();
  const identifierError =
    touched.identifier && !trimmedIdentifier ? t('login.identifierRequired') : null;
  const passwordError = touched.password && !password ? t('login.passwordRequired') : null;
  const problem = mutation.error ? describeProblem(mutation.error, t) : null;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setTouched({ identifier: true, password: true });
    mutation.reset();

    if (!trimmedIdentifier) {
      identifierRef.current?.focus();
      return;
    }

    if (!password) {
      passwordRef.current?.focus();
      return;
    }

    if (mutation.isPending) {
      return;
    }

    mutation.mutate({ identifier: trimmedIdentifier, password });
  }

  return (
    <div className="flex flex-1 flex-col">
      <div className="mx-auto flex w-full max-w-sm flex-1 flex-col justify-center gap-6 px-4 pt-8 pb-16">
        <div className="rounded-3xl bg-linear-to-br from-brand-1/45 via-brand-2/30 to-brand-3/45 p-px shadow-[0_28px_60px_-32px_rgba(91,75,214,0.55)]">
          <div className="rounded-[23px] bg-elevated p-6 backdrop-blur-md">
            <h1 className="text-xl font-semibold tracking-tight text-ink">{t('login.title')}</h1>

            {expired && (
              <p
                className="mt-3 rounded-xl bg-primary/12 px-3 py-2 text-sm text-primary"
                role="status"
              >
                {t('problem.sessionExpired')}
              </p>
            )}

            <form onSubmit={handleSubmit} className="mt-4 flex flex-col gap-3" noValidate>
              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="identifier"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('login.identifier')}
                  </label>
                  <p id="identifier-error" aria-live="polite" className="text-right text-xs text-error">
                    {identifierError}
                  </p>
                </div>
                <input
                  ref={identifierRef}
                  id="identifier"
                  className="text-input"
                  autoComplete="username"
                  required
                  value={identifier}
                  readOnly={mutation.isPending}
                  onChange={(event) => setIdentifier(event.target.value)}
                  onBlur={() => setTouched((prev) => ({ ...prev, identifier: true }))}
                  aria-invalid={identifierError !== null}
                  aria-describedby={identifierError ? 'identifier-error' : undefined}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="password"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('login.password')}
                  </label>
                  <p id="password-error" aria-live="polite" className="text-right text-xs text-error">
                    {passwordError}
                  </p>
                </div>
                <div className="relative">
                  <input
                    ref={passwordRef}
                    id="password"
                    type={showPassword ? 'text' : 'password'}
                    className="text-input pr-10"
                    autoComplete="current-password"
                    required
                    value={password}
                    readOnly={mutation.isPending}
                    onChange={(event) => setPassword(event.target.value)}
                    onBlur={() => setTouched((prev) => ({ ...prev, password: true }))}
                    aria-invalid={passwordError !== null}
                    aria-describedby={passwordError ? 'password-error' : undefined}
                  />
                  <button
                    type="button"
                    aria-pressed={showPassword}
                    aria-label={showPassword ? t('auth.hidePassword') : t('auth.showPassword')}
                    onClick={() => setShowPassword((prev) => !prev)}
                    className="absolute top-1/2 right-1.5 flex h-8 w-8 -translate-y-1/2 cursor-pointer items-center justify-center rounded-lg text-muted hover:bg-ink/6 hover:text-ink"
                  >
                    {showPassword ? (
                      <svg
                        className="h-4 w-4"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth={1.8}
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        aria-hidden="true"
                      >
                        <path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94" />
                        <path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19" />
                        <path d="M1 1l22 22" />
                      </svg>
                    ) : (
                      <svg
                        className="h-4 w-4"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth={1.8}
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        aria-hidden="true"
                      >
                        <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8Z" />
                        <circle cx="12" cy="12" r="3" />
                      </svg>
                    )}
                  </button>
                </div>
              </div>

              {problem && (
                <p
                  className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                  role="alert"
                >
                  {problem.message}
                  {problem.trace && (
                    <span className="mt-0.5 block font-mono text-[0.6875rem] opacity-70">
                      {t('problem.trace', { trace: problem.trace })}
                    </span>
                  )}
                </p>
              )}

              <button
                className="btn btn--filled h-11 w-full"
                type="submit"
                disabled={mutation.isPending}
              >
                {mutation.isPending && (
                  <svg
                    className="h-4 w-4 animate-spin"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={2.5}
                    aria-hidden="true"
                  >
                    <circle cx="12" cy="12" r="9" opacity="0.3" />
                    <path d="M21 12a9 9 0 0 0-9-9" strokeLinecap="round" />
                  </svg>
                )}
                {mutation.isPending ? t('login.submitting') : t('login.submit')}
              </button>
            </form>
          </div>
        </div>

        <Link
          to={authLink('/register', destination)}
          className="text-center text-sm font-medium text-primary"
        >
          {t('login.toRegister')}
        </Link>
      </div>
    </div>
  );
}
