import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { useAuth } from '@core/auth/auth-store';
import {
  describeProblem,
  readProblemCode,
  readProblemDetail,
} from '@core/http/api-problem';
import { useI18nStore, useTranslator, type MessageKey } from '@core/i18n/translator';
import { buildShareLink } from '@core/notebooks/access-code-storage';
import {
  notebookApi,
  type AccessCodeStatus,
  type NotebookShare,
  type NotebookSummary,
} from '@core/notebooks/notebook-api';
import { Modal } from '@core/ui/Modal';

export type PanelMode = 'slug' | 'share' | 'code';

const MAX_SLUG = 60;
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

const TITLE_KEYS: Readonly<Record<PanelMode, MessageKey>> = {
  slug: 'notebooks.panelSlug',
  share: 'notebooks.panelShare',
  code: 'notebooks.panelCode',
};

export interface NotebookPanelProps {
  notebook: Pick<NotebookSummary, 'id' | 'title' | 'slug' | 'ownerUserName'>;
  mode: PanelMode;
  onClose: () => void;
  onChanged: () => void;
  onRenamed?: (nextSlug: string) => void;
}

export function NotebookPanel({
  notebook,
  mode,
  onClose,
  onChanged,
  onRenamed,
}: NotebookPanelProps) {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const { user } = useAuth();
  const userId = user?.id ?? null;
  const queryClient = useQueryClient();

  const [slug, setSlug] = useState(notebook.slug);
  const [slugSubmitted, setSlugSubmitted] = useState(false);

  const [recipient, setRecipient] = useState('');

  const [copiedCode, setCopiedCode] = useState(false);
  const [copiedLink, setCopiedLink] = useState(false);
  const [actionError, setActionError] = useState<unknown>(null);

  const sharesKey = ['notebooks', userId, notebook.id, 'shares'] as const;
  const accessCodeKey = ['notebooks', userId, notebook.id, 'access-code'] as const;

  const sharesQuery = useQuery({
    queryKey: sharesKey,
    queryFn: ({ signal }) => notebookApi.listShares(notebook.id, signal),
    enabled: mode === 'share',
  });

  const codeQuery = useQuery({
    queryKey: accessCodeKey,
    queryFn: ({ signal }) => notebookApi.accessCodeStatus(notebook.id, signal),
    enabled: mode === 'code',
    gcTime: 0,
  });

  const renameMutation = useMutation({
    mutationFn: (nextSlug: string) => notebookApi.rename(notebook.id, nextSlug),
    onMutate: () => setActionError(null),
    onSuccess: (updated) => {
      onChanged();
      onRenamed?.(updated.slug);
      onClose();
    },
    onError: (error) => setActionError(error),
  });

  const addShareMutation = useMutation({
    mutationFn: (target: string) => notebookApi.share(notebook.id, target),
    onMutate: () => setActionError(null),
    onSuccess: () => {
      setRecipient('');
      onChanged();
      void queryClient.invalidateQueries({ queryKey: sharesKey });
    },
    onError: (error) => setActionError(error),
  });

  const revokeShareMutation = useMutation({
    mutationFn: (target: string) => notebookApi.revokeShare(notebook.id, target),
    onMutate: () => setActionError(null),
    onSuccess: () => {
      onChanged();
      void queryClient.invalidateQueries({ queryKey: sharesKey });
    },
    onError: (error) => setActionError(error),
  });

  const issueCodeMutation = useMutation({
    mutationFn: () => notebookApi.issueAccessCode(notebook.id),
    onMutate: () => setActionError(null),
    onSuccess: (issued) => {
      queryClient.setQueryData<AccessCodeStatus>(accessCodeKey, (current) => ({
        isEnabled: true,
        code: issued.code,
        createdAtUtc: current?.createdAtUtc ?? issued.issuedAtUtc,
        updatedAtUtc: issued.issuedAtUtc,
      }));
      setCopiedCode(false);
      setCopiedLink(false);
      void queryClient.invalidateQueries({ queryKey: accessCodeKey });
    },
    onError: (error) => {
      if (readProblemCode(error) === 'notebook_public_access_code_not_allowed') {
        onChanged();
      }
      setActionError(error);
    },
  });

  const disableCodeMutation = useMutation({
    mutationFn: () => notebookApi.disableAccessCode(notebook.id),
    onMutate: () => setActionError(null),
    onSuccess: () => {
      setCopiedCode(false);
      setCopiedLink(false);
      queryClient.setQueryData<AccessCodeStatus>(accessCodeKey, {
        isEnabled: false,
        code: null,
        createdAtUtc: null,
        updatedAtUtc: null,
      });
      void queryClient.invalidateQueries({ queryKey: accessCodeKey });
    },
    onError: (error) => setActionError(error),
  });

  const busy =
    renameMutation.isPending ||
    addShareMutation.isPending ||
    revokeShareMutation.isPending ||
    issueCodeMutation.isPending ||
    disableCodeMutation.isPending;

  const slugValue = slug.trim().toLowerCase();
  const slugValid = slugValue.length > 0 && slugValue.length <= MAX_SLUG && SLUG_PATTERN.test(slugValue);
  const shares = sharesQuery.data ?? [];
  const codeStatus = codeQuery.data ?? null;
  const activeCode = codeStatus?.isEnabled ? codeStatus.code : null;
  const codeUnavailable = Boolean(codeStatus?.isEnabled && codeStatus.code === null);
  const shareLink = activeCode
    ? buildShareLink(notebook.ownerUserName, notebook.slug, activeCode)
    : null;

  const queryError =
    mode === 'share' ? sharesQuery.error : mode === 'code' ? codeQuery.error : null;
  const activeError = actionError ?? queryError;
  const activeCodeName = readProblemCode(activeError);
  const activeDetail = readProblemDetail(activeError);
  const slugTrashConflict =
    activeCodeName === 'notebook_slug_taken' &&
    Boolean(activeDetail?.toLowerCase().includes('trash'));
  const failure = activeError
    ? slugTrashConflict
      ? { message: t('problem.slugTakenInTrash'), trace: null }
      : describeProblem(activeError, t)
    : null;

  function saveSlug(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setSlugSubmitted(true);

    if (!slugValid || busy) {
      return;
    }

    renameMutation.mutate(slugValue);
  }

  function addShare(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    const trimmed = recipient.trim();

    if (!trimmed || busy) {
      return;
    }

    addShareMutation.mutate(trimmed);
  }

  function revoke(share: NotebookShare): void {
    if (busy) {
      return;
    }

    revokeShareMutation.mutate(share.recipient);
  }

  async function copyValue(value: string | null, target: 'code' | 'link'): Promise<void> {
    if (!value) {
      return;
    }

    try {
      await navigator.clipboard.writeText(value);
      if (target === 'code') {
        setCopiedCode(true);
      } else {
        setCopiedLink(true);
      }
    } catch {
      if (target === 'code') {
        setCopiedCode(false);
      } else {
        setCopiedLink(false);
      }
    }
  }

  function formatDate(value: string | null): string {
    return value
      ? new Date(value).toLocaleDateString(locale === 'zh' ? 'zh-CN' : 'en-US', {
          year: 'numeric',
          month: 'short',
          day: 'numeric',
        })
      : '';
  }

  return (
    <Modal title={t(TITLE_KEYS[mode])} subtitle={notebook.title} onClose={onClose}>
      <div className="flex flex-col gap-3">
        {mode === 'slug' && (
          <form className="flex flex-col gap-3" onSubmit={saveSlug} noValidate>
            <div className="flex flex-col gap-1.5">
              <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                <label htmlFor="panel-slug" className="shrink-0 text-xs font-medium text-muted">
                  {t('notebooks.fieldSlug')}
                </label>
                {slugSubmitted && !slugValid && (
                  <p id="panel-slug-error" className="text-right text-xs text-error">
                    {t('notebooks.slugInvalid', { max: MAX_SLUG })}
                  </p>
                )}
              </div>
              <input
                id="panel-slug"
                className="text-input font-mono"
                autoComplete="off"
                data-autofocus
                value={slug}
                onChange={(event) => setSlug(event.target.value)}
                aria-invalid={slugSubmitted && !slugValid}
                aria-describedby={slugSubmitted && !slugValid ? 'panel-slug-error' : undefined}
              />
            </div>
            <p className="text-xs text-muted">{t('notebooks.slugWarning')}</p>
            <div className="flex justify-end">
              <button className="btn btn--filled min-w-24" type="submit" disabled={busy}>
                {busy ? t('notebooks.saving') : t('notebooks.save')}
              </button>
            </div>
          </form>
        )}

        {mode === 'share' && (
          <>
            <form className="flex flex-wrap items-end gap-2" onSubmit={addShare} noValidate>
              <div className="flex min-w-40 flex-1 flex-col gap-1.5">
                <label htmlFor="panel-recipient" className="text-xs font-medium text-muted">
                  {t('notebooks.shareUser')}
                </label>
                <input
                  id="panel-recipient"
                  className="text-input"
                  autoComplete="off"
                  data-autofocus
                  value={recipient}
                  onChange={(event) => setRecipient(event.target.value)}
                />
              </div>
              <button
                className="btn btn--filled h-11"
                type="submit"
                disabled={busy || !recipient.trim()}
              >
                {t('notebooks.shareAdd')}
              </button>
            </form>
            <p className="text-xs text-muted">{t('notebooks.shareUserHint')}</p>

            {sharesQuery.isPending && shares.length === 0 ? (
              <p className="text-sm text-muted">{t('notebooks.loading')}</p>
            ) : shares.length === 0 ? (
              <p className="text-sm text-muted">{t('notebooks.shareEmpty')}</p>
            ) : (
              <ul className="flex flex-col gap-1">
                {shares.map((share) => (
                  <li
                    key={share.recipient}
                    className="flex items-center gap-3 rounded-xl bg-ink/4 px-3 py-2"
                  >
                    <p className="min-w-0 flex-1 truncate font-mono text-sm text-ink">
                      {share.recipient}
                    </p>
                    <button
                      className="btn btn--text text-error"
                      type="button"
                      disabled={busy}
                      onClick={() => revoke(share)}
                    >
                      {t('notebooks.shareRevoke')}
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </>
        )}

        {mode === 'code' && (
          <>
            {codeStatus ? (
              <>
                <p className="text-sm text-ink">
                  {t(codeStatus.isEnabled ? 'notebooks.codeEnabled' : 'notebooks.codeDisabled')}
                  {codeStatus.isEnabled && codeStatus.updatedAtUtc && (
                    <span className="text-muted">
                      {' '}
                      · {t('notebooks.updated', { date: formatDate(codeStatus.updatedAtUtc) })}
                    </span>
                  )}
                </p>
                <p className="text-xs text-muted">{t('notebooks.codeHint')}</p>

                {codeUnavailable && (
                  <p
                    className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                    role="alert"
                  >
                    {t('notebooks.codeUnavailable')}
                  </p>
                )}

                {activeCode && (
                  <div className="flex flex-col gap-3 rounded-xl bg-primary/12 px-3 py-3">
                    <div className="flex flex-col gap-1.5">
                      <p className="text-xs font-medium text-primary">
                        {t('notebooks.codeCurrent')}
                      </p>
                      <div className="flex items-center gap-2">
                        <code className="min-w-0 flex-1 truncate font-mono text-base text-ink">
                          {activeCode}
                        </code>
                        <button
                          className="btn btn--tonal shrink-0"
                          type="button"
                          onClick={() => void copyValue(activeCode, 'code')}
                        >
                          {t(copiedCode ? 'notebooks.copied' : 'notebooks.copy')}
                        </button>
                      </div>
                    </div>

                    {shareLink && (
                      <div className="flex flex-col gap-1.5 border-t border-primary/15 pt-2.5">
                        <p className="text-xs font-medium text-primary">
                          {t('notebooks.codeShareLink')}
                        </p>
                        <div className="flex items-center gap-2">
                          <code className="min-w-0 flex-1 truncate font-mono text-xs text-ink">
                            {shareLink}
                          </code>
                          <button
                            className="btn btn--tonal shrink-0"
                            type="button"
                            onClick={() => void copyValue(shareLink, 'link')}
                          >
                            {t(copiedLink ? 'notebooks.copied' : 'notebooks.copyLink')}
                          </button>
                        </div>
                      </div>
                    )}
                  </div>
                )}

                <div className="flex flex-wrap justify-end gap-2">
                  {codeStatus.isEnabled && (
                    <button
                      className="btn btn--text text-error"
                      type="button"
                      disabled={busy}
                      onClick={() => !busy && disableCodeMutation.mutate()}
                    >
                      {t('notebooks.codeDisable')}
                    </button>
                  )}
                  <button
                    className="btn btn--filled"
                    type="button"
                    disabled={busy}
                    onClick={() => !busy && issueCodeMutation.mutate()}
                  >
                    {t(codeStatus.isEnabled ? 'notebooks.codeRegenerate' : 'notebooks.codeEnable')}
                  </button>
                </div>
              </>
            ) : (
              codeQuery.isPending && <p className="text-sm text-muted">{t('notebooks.loading')}</p>
            )}
          </>
        )}

        {failure && (
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {failure.message}
            {failure.trace && (
              <span className="mt-0.5 block font-mono text-[0.6875rem] opacity-70">
                {t('problem.trace', { trace: failure.trace })}
              </span>
            )}
          </p>
        )}
      </div>
    </Modal>
  );
}
