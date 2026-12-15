import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import type {
  OAuthGrantResponse,
  PersonalAccessTokenResponse,
  PersonalAccessTokenScope,
} from '@core/api';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { oauthApi } from '@core/oauth/oauth-api';
import { tokenApi } from '@core/tokens/token-api';
import {
  DEFAULT_TOKEN_SCOPE,
  getGrantedTier,
  TOKEN_PERMISSIONS,
  TOKEN_SCOPES,
} from '@core/tokens/token-permissions';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { Modal } from '@core/ui/Modal';

const MAX_NAME_LENGTH = 100;
const TOKENS_QUERY_KEY = ['personal-access-tokens'] as const;
const GRANTS_QUERY_KEY = ['oauth-grants'] as const;

type ExpirationOption = '30d' | '90d' | '365d' | 'never';

function computeExpiresAtUtc(option: ExpirationOption): string | null {
  if (option === 'never') {
    return null;
  }

  const days = option === '30d' ? 30 : option === '90d' ? 90 : 365;
  return new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString();
}

function getTokenStatus(token: PersonalAccessTokenResponse): 'active' | 'expired' | 'revoked' {
  if (token.revokedAtUtc !== null) {
    return 'revoked';
  }

  if (token.expiresAtUtc !== null && Date.parse(token.expiresAtUtc) <= Date.now()) {
    return 'expired';
  }

  return 'active';
}

export function TokensPage() {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const queryClient = useQueryClient();

  const [createOpen, setCreateOpen] = useState(false);
  const [name, setName] = useState('');
  const [scope, setScope] = useState<PersonalAccessTokenScope>(DEFAULT_TOKEN_SCOPE);
  const [expiration, setExpiration] = useState<ExpirationOption>('90d');
  const [nameError, setNameError] = useState<string | null>(null);
  const [createdPlaintext, setCreatedPlaintext] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<PersonalAccessTokenResponse | null>(null);
  const [revokeGrantTarget, setRevokeGrantTarget] = useState<OAuthGrantResponse | null>(null);
  const [deleteGrantTarget, setDeleteGrantTarget] = useState<OAuthGrantResponse | null>(null);

  const tokensQuery = useQuery({
    queryKey: TOKENS_QUERY_KEY,
    queryFn: () => tokenApi.list(),
  });

  const grantsQuery = useQuery({
    queryKey: GRANTS_QUERY_KEY,
    queryFn: () => oauthApi.listGrants(),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      tokenApi.create({
        name: name.trim(),
        scope,
        expiresAtUtc: computeExpiresAtUtc(expiration),
      }),
    onSuccess: (response) => {
      setCreateOpen(false);
      setName('');
      setScope(DEFAULT_TOKEN_SCOPE);
      setExpiration('90d');
      setNameError(null);
      setCopied(false);
      setCreatedPlaintext(response.plaintextToken);
      void queryClient.invalidateQueries({ queryKey: TOKENS_QUERY_KEY });
    },
  });

  const revokeMutation = useMutation({
    mutationFn: (tokenId: string) => tokenApi.revoke(tokenId),
    onSuccess: () => {
      setRevokeTarget(null);
      void queryClient.invalidateQueries({ queryKey: TOKENS_QUERY_KEY });
    },
  });

  const revokeGrantMutation = useMutation({
    mutationFn: (familyId: string) => oauthApi.revokeGrant(familyId),
    onSuccess: () => {
      setRevokeGrantTarget(null);
      void queryClient.invalidateQueries({ queryKey: GRANTS_QUERY_KEY });
    },
  });

  const deleteGrantMutation = useMutation({
    mutationFn: (familyId: string) => oauthApi.deleteGrantHistory(familyId),
    onSuccess: () => {
      setDeleteGrantTarget(null);
      void queryClient.invalidateQueries({ queryKey: GRANTS_QUERY_KEY });
    },
  });

  function formatDate(iso: string): string {
    return new Intl.DateTimeFormat(locale === 'zh' ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    }).format(new Date(iso));
  }

  function openCreateModal(): void {
    createMutation.reset();
    setName('');
    setScope(DEFAULT_TOKEN_SCOPE);
    setExpiration('90d');
    setNameError(null);
    setCreateOpen(true);
  }

  function handleCreateSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    const trimmed = name.trim();
    if (!trimmed) {
      setNameError(t('tokens.nameRequired'));
      return;
    }

    if (trimmed.length > MAX_NAME_LENGTH) {
      setNameError(t('tokens.nameTooLong', { max: MAX_NAME_LENGTH }));
      return;
    }

    setNameError(null);
    createMutation.mutate();
  }

  async function handleCopyPlaintext(): Promise<void> {
    if (!createdPlaintext) {
      return;
    }

    try {
      await navigator.clipboard.writeText(createdPlaintext);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  }

  const tokens = tokensQuery.data ?? [];
  const grants = grantsQuery.data ?? [];

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-1 flex-col gap-6 px-4 py-6 sm:px-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="flex flex-col gap-1">
          <Link to="/" className="text-xs font-medium text-muted transition-colors hover:text-ink">
            ← {t('tokens.backHome')}
          </Link>
          <h1 className="text-2xl font-semibold tracking-tight text-ink">{t('tokens.title')}</h1>
          <p className="text-sm text-muted">{t('tokens.subtitle')}</p>
        </div>

        <button type="button" className="btn btn--filled" onClick={openCreateModal}>
          {t('tokens.new')}
        </button>
      </div>

      {createdPlaintext !== null && (
        <section
          aria-live="polite"
          className="flex flex-col gap-3 rounded-2xl border border-primary/35 bg-primary/8 p-4"
        >
          <div className="flex items-start justify-between gap-3">
            <div className="flex flex-col gap-1">
              <h2 className="text-sm font-semibold text-ink">{t('tokens.createdTitle')}</h2>
              <p className="text-xs text-muted">{t('tokens.createdWarning')}</p>
            </div>
            <button
              type="button"
              className="btn btn--text px-2 py-1 text-xs"
              onClick={() => setCreatedPlaintext(null)}
            >
              {t('notebooks.close')}
            </button>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <code className="min-w-0 flex-1 overflow-x-auto rounded-xl border border-line-strong/30 bg-elevated px-3 py-2 font-mono text-xs text-ink select-all">
              {createdPlaintext}
            </code>
            <button
              type="button"
              className="btn btn--tonal shrink-0"
              onClick={() => void handleCopyPlaintext()}
            >
              {copied ? t('notebooks.copied') : t('notebooks.copy')}
            </button>
          </div>
        </section>
      )}

      {tokensQuery.isPending ? (
        <p className="text-sm text-muted">{t('tokens.loading')}</p>
      ) : tokensQuery.isError ? (
        <div className="flex items-center gap-3 rounded-2xl border border-error/30 bg-error/5 p-4 text-sm text-error">
          <span>{describeProblem(tokensQuery.error, t).message}</span>
          <button
            type="button"
            className="btn btn--text"
            onClick={() => void tokensQuery.refetch()}
          >
            {t('notebooks.retry')}
          </button>
        </div>
      ) : tokens.length === 0 ? (
        <div className="rounded-2xl border border-line-strong/40 bg-elevated/60 px-6 py-12 text-center text-sm text-muted">
          {t('tokens.empty')}
        </div>
      ) : (
        <ul className="flex flex-col gap-3">
          {tokens.map((token) => {
            const status = getTokenStatus(token);
            const scopeLabel = t(TOKEN_PERMISSIONS[token.scope].label);
            const statusLabel =
              status === 'active'
                ? t('tokens.statusActive')
                : status === 'expired'
                  ? t('tokens.statusExpired')
                  : t('tokens.statusRevoked');
            const statusClass =
              status === 'active'
                ? 'bg-primary/15 text-primary'
                : status === 'expired'
                  ? 'bg-ink/10 text-muted'
                  : 'bg-error/12 text-error';

            return (
              <li
                key={token.id}
                className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-line-strong/40 bg-elevated/80 px-4 py-3.5"
              >
                <div className="flex min-w-0 flex-col gap-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="truncate font-medium text-ink">{token.name}</span>
                    <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${statusClass}`}>
                      {statusLabel}
                    </span>
                    <span className="rounded-full bg-ink/6 px-2 py-0.5 text-xs text-muted">
                      {scopeLabel}
                    </span>
                  </div>

                  <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted">
                    <code className="font-mono text-ink/80">{token.tokenPrefix}…</code>
                    <span>{t('tokens.metaCreated', { date: formatDate(token.createdAtUtc) })}</span>
                    <span>
                      {token.expiresAtUtc
                        ? t('tokens.metaExpires', { date: formatDate(token.expiresAtUtc) })
                        : t('tokens.metaNeverExpires')}
                    </span>
                    <span>
                      {token.lastUsedAtUtc
                        ? t('tokens.metaLastUsed', { date: formatDate(token.lastUsedAtUtc) })
                        : t('tokens.metaNeverUsed')}
                    </span>
                  </div>
                </div>

                {token.revokedAtUtc === null && (
                  <button
                    type="button"
                    className="btn btn--text text-error hover:bg-error/10"
                    onClick={() => {
                      revokeMutation.reset();
                      setRevokeTarget(token);
                    }}
                  >
                    {t('tokens.revoke')}
                  </button>
                )}
              </li>
            );
          })}
        </ul>
      )}

      <section className="flex flex-col gap-3 pt-4">
        <div className="flex flex-col gap-0.5">
          <h2 className="text-lg font-semibold tracking-tight text-ink">
            {t('oauth.connectedAppsTitle')}
          </h2>
          <p className="text-sm text-muted">{t('oauth.connectedAppsSubtitle')}</p>
        </div>

        {grantsQuery.isPending ? (
          <p className="text-sm text-muted">{t('tokens.loading')}</p>
        ) : grantsQuery.isError ? (
          <p className="text-sm text-error">{describeProblem(grantsQuery.error, t).message}</p>
        ) : grants.length === 0 ? (
          <div className="rounded-2xl border border-line-strong/40 bg-elevated/60 px-6 py-8 text-center text-sm text-muted">
            {t('oauth.connectedAppsEmpty')}
          </div>
        ) : (
          <ul className="flex flex-col gap-3">
            {grants.map((grant) => {
              const tier = getGrantedTier(grant.scopes);
              const isRevoked = grant.isRevoked;

              return (
                <li
                  key={grant.familyId}
                  className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-line-strong/40 bg-elevated/80 px-4 py-3.5"
                >
                  <div className="flex min-w-0 flex-col gap-1.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="truncate font-medium text-ink">{grant.clientName}</span>
                      {tier && !isRevoked && (
                        <span className="rounded-full bg-ink/6 px-2 py-0.5 text-xs text-muted">
                          {t(TOKEN_PERMISSIONS[tier].label)}
                        </span>
                      )}
                      {isRevoked && (
                        <span className="rounded-full bg-ink/10 px-2 py-0.5 text-xs font-medium text-muted">
                          {t('oauth.revoked')}
                        </span>
                      )}
                    </div>
                    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted">
                      <span>
                        {t('tokens.metaCreated', { date: formatDate(grant.createdAtUtc) })}
                      </span>
                      <span>
                        {t('tokens.metaExpires', { date: formatDate(grant.expiresAtUtc) })}
                      </span>
                    </div>
                  </div>

                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      className="btn btn--text text-error hover:bg-error/10"
                      onClick={() => {
                        deleteGrantMutation.reset();
                        setDeleteGrantTarget(grant);
                      }}
                    >
                      {t('oauth.delete')}
                    </button>
                    {!isRevoked && (
                      <button
                        type="button"
                        className="btn btn--text text-error hover:bg-error/10"
                        onClick={() => {
                          revokeGrantMutation.reset();
                          setRevokeGrantTarget(grant);
                        }}
                      >
                        {t('tokens.revoke')}
                      </button>
                    )}
                  </div>
                </li>
              );
            })}
          </ul>
        )}
      </section>

      {createOpen && (
        <Modal title={t('tokens.new')} onClose={() => setCreateOpen(false)}>
          <form className="flex flex-col gap-4" onSubmit={handleCreateSubmit} noValidate>
            <div className="flex flex-col gap-1.5">
              <label htmlFor="pat-name" className="text-sm font-medium text-ink">
                {t('tokens.fieldName')}
              </label>
              <input
                id="pat-name"
                type="text"
                className="text-input"
                value={name}
                maxLength={MAX_NAME_LENGTH}
                placeholder={t('tokens.fieldNamePlaceholder')}
                onChange={(event) => {
                  setName(event.target.value);
                  if (nameError) {
                    setNameError(null);
                  }
                }}
                autoFocus
              />
              {nameError && (
                <p className="text-xs text-error" role="alert">
                  {nameError}
                </p>
              )}
            </div>

            <div className="flex flex-col gap-1.5">
              <label htmlFor="pat-scope" className="text-sm font-medium text-ink">
                {t('tokens.fieldScope')}
              </label>
              <select
                id="pat-scope"
                className="text-input"
                value={scope}
                onChange={(event) => setScope(event.target.value as PersonalAccessTokenScope)}
              >
                {TOKEN_SCOPES.map((tier) => (
                  <option key={tier} value={tier}>
                    {t(TOKEN_PERMISSIONS[tier].label)}
                  </option>
                ))}
              </select>
              <p className="text-xs text-muted">{t(TOKEN_PERMISSIONS[scope].description)}</p>
            </div>

            <div className="flex flex-col gap-1.5">
              <label htmlFor="pat-expiration" className="text-sm font-medium text-ink">
                {t('tokens.fieldExpiration')}
              </label>
              <select
                id="pat-expiration"
                className="text-input"
                value={expiration}
                onChange={(event) => setExpiration(event.target.value as ExpirationOption)}
              >
                <option value="30d">{t('tokens.exp30d')}</option>
                <option value="90d">{t('tokens.exp90d')}</option>
                <option value="365d">{t('tokens.exp365d')}</option>
                <option value="never">{t('tokens.expNever')}</option>
              </select>
            </div>

            {createMutation.isError && (
              <p className="text-xs text-error" role="alert">
                {describeProblem(createMutation.error, t).message}
              </p>
            )}

            <div className="flex justify-end gap-2">
              <button
                type="button"
                className="btn btn--text"
                disabled={createMutation.isPending}
                onClick={() => setCreateOpen(false)}
              >
                {t('notebooks.cancel')}
              </button>
              <button type="submit" className="btn btn--filled" disabled={createMutation.isPending}>
                {createMutation.isPending ? t('tokens.creating') : t('tokens.create')}
              </button>
            </div>
          </form>
        </Modal>
      )}

      {revokeTarget !== null && (
        <ConfirmModal
          title={t('tokens.confirmRevokeTitle')}
          body={t('tokens.confirmRevokeBody', { name: revokeTarget.name })}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={revokeMutation.isPending ? t('tokens.revoking') : t('tokens.revoke')}
          confirmTone="danger"
          pending={revokeMutation.isPending}
          error={
            revokeMutation.isError ? (
              <p className="text-xs text-error" role="alert">
                {describeProblem(revokeMutation.error, t).message}
              </p>
            ) : undefined
          }
          onCancel={() => setRevokeTarget(null)}
          onConfirm={() => revokeMutation.mutate(revokeTarget.id)}
        />
      )}

      {revokeGrantTarget !== null && (
        <ConfirmModal
          title={t('oauth.confirmRevokeTitle')}
          body={t('oauth.confirmRevokeBody', { name: revokeGrantTarget.clientName })}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={revokeGrantMutation.isPending ? t('tokens.revoking') : t('tokens.revoke')}
          confirmTone="danger"
          pending={revokeGrantMutation.isPending}
          error={
            revokeGrantMutation.isError ? (
              <p role="alert">{describeProblem(revokeGrantMutation.error, t).message}</p>
            ) : undefined
          }
          onCancel={() => setRevokeGrantTarget(null)}
          onConfirm={() => revokeGrantMutation.mutate(revokeGrantTarget.familyId)}
        />
      )}

      {deleteGrantTarget !== null && (
        <ConfirmModal
          title={t('oauth.confirmDeleteTitle')}
          body={t('oauth.confirmDeleteBody', { name: deleteGrantTarget.clientName })}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={deleteGrantMutation.isPending ? t('oauth.deleting') : t('oauth.delete')}
          confirmTone="danger"
          pending={deleteGrantMutation.isPending}
          error={
            deleteGrantMutation.isError ? (
              <p className="text-xs text-error" role="alert">
                {describeProblem(deleteGrantMutation.error, t).message}
              </p>
            ) : undefined
          }
          onCancel={() => setDeleteGrantTarget(null)}
          onConfirm={() => deleteGrantMutation.mutate(deleteGrantTarget.familyId)}
        />
      )}
    </div>
  );
}
