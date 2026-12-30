import type { ProblemDetails } from '../api';
import { translate } from '../i18n/translator';
import type { MessageKey, TranslateFn } from '../i18n/translator';
import { HttpError } from './http-error';

export interface ProblemDescription {
  message: string;
  trace: string | null;
}

const CODE_KEYS: Readonly<Record<string, MessageKey>> = {
  email_already_registered: 'problem.emailTaken',
  user_name_taken: 'problem.userNameTaken',
  registration_disabled: 'problem.registrationDisabled',
  invalid_credentials: 'problem.invalidCredentials',
  invalid_refresh_token: 'problem.sessionExpired',
  invalid_token: 'problem.invalidSession',
  user_not_found: 'problem.userNotFound',
  personal_access_token_not_found: 'problem.tokenNotFound',
  invalid_personal_access_token_scope: 'problem.invalidRequest',
  invalid_personal_access_token_expiration: 'problem.tokenExpirationInvalid',
  personal_access_token_limit_reached: 'problem.tokenLimitReached',
  oauth_grant_not_found: 'problem.oauthGrantNotFound',
  notebook_not_found: 'problem.notFound',
  notebook_in_trash: 'problem.notebookInTrash',
  notebook_not_in_trash: 'problem.notebookNotInTrash',
  notebook_title_taken: 'problem.titleTaken',
  notebook_slug_taken: 'problem.slugTaken',
  notebook_icon_invalid: 'problem.invalidIcon',
  notebook_visibility_invalid: 'problem.invalidRequest',
  notebook_share_owner: 'problem.shareOwner',
  notebook_share_recipient_invalid: 'problem.invalidRecipient',
  notebook_share_recipient_not_found: 'problem.recipientNotFound',
  notebook_public_access_code_not_allowed: 'problem.publicAccessCodeNotAllowed',
  page_not_found: 'problem.pageNotFound',
  page_parent_not_found: 'problem.pageParentNotFound',
  page_after_not_found: 'problem.pageAfterNotFound',
  page_slug_taken: 'problem.pageSlugTaken',
  page_slug_taken_in_trash: 'problem.pageSlugTakenInTrash',
  page_icon_invalid: 'problem.invalidIcon',
  page_in_trash: 'problem.pageInTrash',
  page_not_in_trash: 'problem.conflict',
  page_not_trash_root: 'problem.pageNotTrashRoot',
  page_move_cycle: 'problem.pageMoveCycle',
  page_max_depth_exceeded: 'problem.pageMaxDepthExceeded',
  page_trash_entry_changed: 'problem.pageTrashEntryChanged',
  page_hierarchy_corrupt: 'problem.pageHierarchyCorrupt',
  page_max_blocks_exceeded: 'problem.pageMaxBlocksExceeded',
  block_not_found: 'problem.blockNotFound',
  block_parent_not_found: 'problem.blockParentNotFound',
  block_after_not_found: 'problem.blockAfterNotFound',
  block_version_conflict: 'problem.blockVersionConflict',
  block_type_change_has_children: 'problem.blockTypeChangeHasChildren',
  block_move_cycle: 'problem.blockMoveCycle',
  block_max_depth_exceeded: 'problem.blockMaxDepthExceeded',
  block_type_invalid: 'problem.invalidRequest',
  block_payload_invalid: 'problem.blockPayloadInvalid',
  block_parent_cannot_have_children: 'problem.blockParentCannotHaveChildren',
  block_duplicate_temp_id: 'problem.invalidRequest',
  block_invalid_temp_id: 'problem.invalidRequest',
  block_unknown_temp_id: 'problem.invalidRequest',
  concurrency_conflict: 'problem.concurrencyConflict',
  'media.storage_quota_exceeded': 'problem.mediaStorageQuotaExceeded',
  'media.instance_storage_limit_reached': 'problem.mediaInstanceStorageLimitReached',
  'media.storage_unavailable': 'problem.mediaStorageUnavailable',
  'media.file_too_large': 'problem.mediaFileTooLarge',
  'media.unsupported_file_type': 'problem.mediaUnsupportedFileType',
  'media.empty_file': 'problem.mediaEmptyFile',
  ai_session_not_found: 'problem.aiSessionNotFound',
  ai_session_title_invalid: 'problem.aiSessionTitleInvalid',
  ai_session_busy: 'problem.aiSessionBusy',
  ai_session_conflict: 'problem.aiSessionConflict',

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

export function describeProblem(error: unknown, t: TranslateFn = translate): ProblemDescription {
  if (!(error instanceof HttpError)) {
    return { message: t('problem.unknown'), trace: null };
  }

  if (error.status === 0) {
    return { message: t('problem.network'), trace: null };
  }

  const problem = readProblem(error);
  const key = problem.code ? CODE_KEYS[problem.code] : undefined;
  const detail =
    error.status < 500 && problem.detail && problem.detail.trim().length > 0
      ? problem.detail.trim()
      : null;
  const message = key
    ? t(key)
    : (detail ?? t('problem.httpStatus', { status: error.status }));

  return { message, trace: error.status >= 500 ? problem.traceId : null };
}

export function readProblemCode(error: unknown): string | null {
  if (!(error instanceof HttpError)) {
    return null;
  }
  return readProblem(error).code;
}

export function readProblemDetail(error: unknown): string | null {
  if (!(error instanceof HttpError)) {
    return null;
  }
  return readProblem(error).detail;
}

function readProblem(error: HttpError): {
  code: string | null;
  detail: string | null;
  traceId: string | null;
} {
  const body = error.body as Partial<ProblemDetails> | null;

  return {
    code: typeof body?.code === 'string' ? body.code : null,
    detail: typeof body?.detail === 'string' ? body.detail : null,
    traceId: typeof body?.traceId === 'string' ? body.traceId : null,
  };
}
