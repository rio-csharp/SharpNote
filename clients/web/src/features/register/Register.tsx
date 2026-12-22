import { useMutation } from '@tanstack/react-query';
import { useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import type { RegisterRequest } from '@core/api';
import { sessionManager } from '@core/auth/session-manager';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { authLink, safeDestination } from '@core/routing/return-url';

const MAX_EMAIL_LENGTH = 256;
const MIN_USER_NAME_LENGTH = 3;
const MAX_USER_NAME_LENGTH = 32;
const MAX_DISPLAY_NAME_LENGTH = 40;
const MIN_PASSWORD_LENGTH = 8;
const MAX_PASSWORD_LENGTH = 128;
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const USER_NAME_PATTERN = /^[A-Za-z0-9_]+$/;

export function Register() {
  const t = useTranslator();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const destination = safeDestination(searchParams.get('returnUrl'));

  const [email, setEmail] = useState('');
  const [userName, setUserName] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [touched, setTouched] = useState({
    email: false,
    userName: false,
    displayName: false,
    password: false,
  });

  const emailRef = useRef<HTMLInputElement>(null);
  const userNameRef = useRef<HTMLInputElement>(null);
  const displayNameRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);

  const mutation = useMutation({
    mutationFn: (request: RegisterRequest) => sessionManager.register(request),
    onSuccess: (saved) => {
      if (saved) {
        void navigate(destination, { replace: true });
      }
    },
  });

  function validateEmail(value: string): string | null {
    const trimmed = value.trim();
    if (!trimmed) {
      return t('register.emailRequired');
    }

    if (!EMAIL_PATTERN.test(trimmed)) {
      return t('register.emailInvalid');
    }

    return trimmed.length > MAX_EMAIL_LENGTH
      ? t('register.emailTooLong', { max: MAX_EMAIL_LENGTH })
      : null;
  }

  function validateUserName(value: string): string | null {
    const trimmed = value.trim();
    if (!trimmed) {
      return t('register.userNameRequired');
    }

    if (trimmed.length < MIN_USER_NAME_LENGTH) {
      return t('register.userNameTooShort', { min: MIN_USER_NAME_LENGTH });
    }

    if (trimmed.length > MAX_USER_NAME_LENGTH) {
      return t('register.userNameTooLong', { max: MAX_USER_NAME_LENGTH });
    }

    return USER_NAME_PATTERN.test(trimmed) ? null : t('register.userNameInvalid');
  }

  function validateDisplayName(value: string): string | null {
    const trimmed = value.trim();
    if (!trimmed) {
      return t('register.displayNameRequired');
    }

    return trimmed.length > MAX_DISPLAY_NAME_LENGTH
      ? t('register.displayNameTooLong', { max: MAX_DISPLAY_NAME_LENGTH })
      : null;
  }

  function validatePassword(value: string): string | null {
    if (!value) {
      return t('register.passwordRequired');
    }

    if (value.length < MIN_PASSWORD_LENGTH) {
      return t('register.passwordTooShort', { min: MIN_PASSWORD_LENGTH });
    }

    return value.length > MAX_PASSWORD_LENGTH
      ? t('register.passwordTooLong', { max: MAX_PASSWORD_LENGTH })
      : null;
  }

  const rawEmailError = validateEmail(email);
  const rawUserNameError = validateUserName(userName);
  const rawDisplayNameError = validateDisplayName(displayName);
  const rawPasswordError = validatePassword(password);

  const emailError = touched.email ? rawEmailError : null;
  const userNameError = touched.userName ? rawUserNameError : null;
  const displayNameError = touched.displayName ? rawDisplayNameError : null;
  const passwordError = touched.password ? rawPasswordError : null;
  const problem = mutation.error ? describeProblem(mutation.error, t) : null;

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setTouched({ email: true, userName: true, displayName: true, password: true });
    mutation.reset();

    if (rawEmailError) {
      emailRef.current?.focus();
      return;
    }

    if (rawUserNameError) {
      userNameRef.current?.focus();
      return;
    }

    if (rawDisplayNameError) {
      displayNameRef.current?.focus();
      return;
    }

    if (rawPasswordError) {
      passwordRef.current?.focus();
      return;
    }

    if (mutation.isPending) {
      return;
    }

    mutation.mutate({
      email: email.trim(),
      userName: userName.trim(),
      displayName: displayName.trim(),
      password,
    });
  }

  return (
    <div className="flex flex-1 flex-col">
      <div className="mx-auto flex w-full max-w-sm flex-1 flex-col justify-center gap-6 px-4 pt-8 pb-16">
        <div className="rounded-3xl bg-linear-to-br from-brand-1/45 via-brand-2/30 to-brand-3/45 p-px shadow-[0_28px_60px_-32px_rgba(91,75,214,0.55)]">
          <div className="rounded-[23px] bg-elevated p-6 backdrop-blur-md">
            <h1 className="text-xl font-semibold tracking-tight text-ink">{t('register.title')}</h1>

            <form onSubmit={handleSubmit} className="mt-4 flex flex-col gap-3" noValidate>
              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="email"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('register.email')}
                  </label>
                  <p id="email-error" aria-live="polite" className="text-right text-xs text-error">
                    {emailError}
                  </p>
                </div>
                <input
                  ref={emailRef}
                  id="email"
                  type="email"
                  className="text-input"
                  autoComplete="email"
                  required
                  value={email}
                  readOnly={mutation.isPending}
                  onChange={(event) => setEmail(event.target.value)}
                  onBlur={() => setTouched((prev) => ({ ...prev, email: true }))}
                  aria-invalid={emailError !== null}
                  aria-describedby={emailError ? 'email-error' : undefined}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="userName"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('register.userName')}
                  </label>
                  <p id="userName-error" aria-live="polite" className="text-right text-xs text-error">
                    {userNameError}
                  </p>
                </div>
                <input
                  ref={userNameRef}
                  id="userName"
                  className="text-input"
                  autoComplete="username"
                  required
                  value={userName}
                  readOnly={mutation.isPending}
                  onChange={(event) => setUserName(event.target.value)}
                  onBlur={() => setTouched((prev) => ({ ...prev, userName: true }))}
                  aria-invalid={userNameError !== null}
                  aria-describedby={userNameError ? 'userName-error' : undefined}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="displayName"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('register.displayName')}
                  </label>
                  <p id="displayName-error" aria-live="polite" className="text-right text-xs text-error">
                    {displayNameError}
                  </p>
                </div>
                <input
                  ref={displayNameRef}
                  id="displayName"
                  className="text-input"
                  autoComplete="nickname"
                  required
                  value={displayName}
                  readOnly={mutation.isPending}
                  onChange={(event) => setDisplayName(event.target.value)}
                  onBlur={() => setTouched((prev) => ({ ...prev, displayName: true }))}
                  aria-invalid={displayNameError !== null}
                  aria-describedby={displayNameError ? 'displayName-error' : undefined}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="password"
                    className="shrink-0 text-xs font-medium text-muted after:ml-0.5 after:text-error after:content-['*']"
                  >
                    {t('register.password')}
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
                    autoComplete="new-password"
                    required
                    value={password}
                    readOnly={mutation.isPending}
                    onChange={(event) => setPassword(event.target.value)}
                    onBlur={() => setTouched((prev) => ({ ...prev, password: true }))}
                    aria-invalid={passwordError !== null}
                    aria-describedby={passwordError ? 'password-hint password-error' : 'password-hint'}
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
                <p id="password-hint" className="text-xs text-muted">
                  {t('auth.passwordHint')}
                </p>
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
                {mutation.isPending ? t('register.submitting') : t('register.submit')}
              </button>
            </form>
          </div>
        </div>

        <Link
          to={authLink('/login', destination)}
          className="text-center text-sm font-medium text-primary"
        >
          {t('register.toLogin')}
        </Link>
      </div>
    </div>
  );
}
