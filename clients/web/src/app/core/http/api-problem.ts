import { HttpErrorResponse } from '@angular/common/http';
import type { ProblemDetails } from '../api';
import type { MessageKey, Translator } from '../i18n/translator';

// SharpNote.Host writes both fields into ProblemDetails.Extensions, and
// Host/Hosting/OpenApiExtensions.cs documents them, but core/api was generated before
// that transformer landed: run `npm run api:types` against a current server and this
// intersection becomes redundant.
type ApiProblem = ProblemDetails & { code?: string | null; traceId?: string | null };

export interface ProblemDescription {
  message: string;
  trace: string | null;
}

/** Every code Application/Common/Error.cs and Host/ErrorHandling/ApiProblemDetails.cs can emit. */
const CODE_KEYS: Readonly<Record<string, MessageKey>> = {
  email_already_registered: 'problem.emailTaken',
  user_name_taken: 'problem.userNameTaken',
  registration_disabled: 'problem.registrationDisabled',
  invalid_credentials: 'problem.invalidCredentials',
  invalid_refresh_token: 'problem.sessionExpired',
  invalid_token: 'problem.invalidSession',
  user_not_found: 'problem.userNotFound',
  notebook_not_found: 'problem.notFound',
  notebook_in_trash: 'problem.notebookInTrash',
  notebook_not_in_trash: 'problem.conflict',
  notebook_slug_taken: 'problem.slugTaken',
  notebook_visibility_invalid: 'problem.invalidRequest',
  notebook_sort_invalid: 'problem.invalidRequest',
  notebook_share_owner: 'problem.shareOwner',
  notebook_role_invalid: 'problem.invalidRequest',

  validation_error: 'problem.validation',
  invalid_request: 'problem.invalidRequest',
  unauthorized: 'problem.invalidSession',
  missing_token: 'problem.signInRequired',
  token_expired: 'problem.sessionExpired',
  forbidden: 'problem.forbidden',
  not_found: 'problem.notFound',
  method_not_allowed: 'problem.invalidRequest',
  unsupported_media_type: 'problem.invalidRequest',
  conflict: 'problem.conflict',
  too_many_requests: 'problem.tooManyRequests',
  unexpected_error: 'problem.unknown',
};

export function describeProblem(error: unknown, i18n: Translator): ProblemDescription {
  if (!(error instanceof HttpErrorResponse)) {
    return { message: i18n.t('problem.unknown'), trace: null };
  }

  if (error.status === 0) {
    return { message: i18n.t('problem.network'), trace: null };
  }

  const problem = readProblem(error);
  const key = problem.code ? CODE_KEYS[problem.code] : undefined;
  // Server detail is untranslated English, so it is only worth showing when status alone
  // would tell the visitor nothing (an unknown 4xx).
  const message = key
    ? i18n.t(key)
    : (problem.detail ?? i18n.t('problem.httpStatus', { status: error.status }));

  return { message, trace: error.status >= 500 ? problem.traceId : null };
}

function readProblem(error: HttpErrorResponse): {
  code: string | null;
  detail: string | null;
  traceId: string | null;
} {
  const body = error.error as Partial<ApiProblem> | null;

  return {
    code: typeof body?.code === 'string' ? body.code : null,
    detail: typeof body?.detail === 'string' ? body.detail : null,
    traceId: typeof body?.traceId === 'string' ? body.traceId : null,
  };
}
