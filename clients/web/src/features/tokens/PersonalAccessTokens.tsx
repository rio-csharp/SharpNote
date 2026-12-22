import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import type { PersonalAccessTokenResponse } from '@core/api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { MCP_PERMISSIONS } from '@core/permissions/mcp-permissions';
import { tokenApi } from '@core/tokens/token-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { CreateTokenDialog } from './CreateTokenDialog';

export function PersonalAccessTokens() {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const userId = user?.id ?? null;
  const queryKey = ['personal-access-tokens', userId] as const;

  const [createOpen, setCreateOpen] = useState(false);
  const [revokeTarget, setRevokeTarget] = useState<PersonalAccessTokenResponse | null>(null);

  const tokensQuery = useQuery({
    queryKey,
    queryFn: () => tokenApi.list(),
  });

  const revokeMutation = useMutation({
    mutationFn: (tokenId: string) => tokenApi.revoke(tokenId),
    onSuccess: () => {
      setRevokeTarget(null);
      void queryClient.invalidateQueries({ queryKey });
    },
  });

  function formatDate(iso: string): string {
    return new Intl.DateTimeFormat(locale === 'zh' ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    }).format(new Date(iso));
  }

  const tokens = tokensQuery.data ?? [];

  return (
    <section className="flex flex-col gap-4">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="flex flex-col gap-1">
          <h2 className="text-lg font-semibold tracking-tight text-ink">{t('tokens.title')}</h2>
          <p className="text-sm text-muted">{t('tokens.subtitle')}</p>
        </div>

        <button type="button" className="btn btn--filled" onClick={() => setCreateOpen(true)}>
          {t('tokens.new')}
        </button>
      </div>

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
        <div className="rounded-2xl border border-line-strong/40 bg-elevated/60 px-6 py-10 text-center text-sm text-muted">
          {t('tokens.empty')}
        </div>
      ) : (
        <ul className="flex flex-col gap-3">
          {tokens.map((token) => (
            <li
              key={token.id}
              className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-line-strong/40 bg-elevated/80 px-4 py-3.5"
            >
              <div className="flex min-w-0 flex-col gap-1.5">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="truncate font-medium text-ink">{token.name}</span>
                  <span className="rounded-full bg-ink/6 px-2 py-0.5 text-xs text-muted">
                    {t(MCP_PERMISSIONS[token.scope].label)}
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
            </li>
          ))}
        </ul>
      )}

      {createOpen && (
        <CreateTokenDialog
          onClose={() => setCreateOpen(false)}
          onCreated={() => void queryClient.invalidateQueries({ queryKey })}
        />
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
    </section>
  );
}
