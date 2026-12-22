import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import type { OAuthGrantResponse } from '@core/api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator } from '@core/i18n/translator';
import { oauthApi } from '@core/oauth/oauth-api';
import { getGrantedTier, MCP_PERMISSIONS } from '@core/permissions/mcp-permissions';
import { ConfirmModal } from '@core/ui/ConfirmModal';

export function ConnectedApps() {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const queryKey = ['oauth-grants', user?.id ?? null] as const;

  const [revokeTarget, setRevokeTarget] = useState<OAuthGrantResponse | null>(null);

  const grantsQuery = useQuery({
    queryKey,
    queryFn: () => oauthApi.listGrants(),
  });

  const revokeMutation = useMutation({
    mutationFn: (sessionId: string) => oauthApi.revokeGrant(sessionId),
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

  const grants = grantsQuery.data ?? [];

  return (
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
        <div className="flex items-center gap-3 rounded-2xl border border-error/30 bg-error/5 p-4 text-sm text-error">
          <span>{describeProblem(grantsQuery.error, t).message}</span>
          <button
            type="button"
            className="btn btn--text"
            onClick={() => void grantsQuery.refetch()}
          >
            {t('notebooks.retry')}
          </button>
        </div>
      ) : grants.length === 0 ? (
        <div className="rounded-2xl border border-line-strong/40 bg-elevated/60 px-6 py-8 text-center text-sm text-muted">
          {t('oauth.connectedAppsEmpty')}
        </div>
      ) : (
        <ul className="flex flex-col gap-3">
          {grants.map((grant) => {
            const tier = getGrantedTier(grant.scopes);

            return (
              <li
                key={grant.sessionId}
                className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-line-strong/40 bg-elevated/80 px-4 py-3.5"
              >
                <div className="flex min-w-0 flex-col gap-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="truncate font-medium text-ink">{grant.clientName}</span>
                    {tier && (
                      <span className="rounded-full bg-ink/6 px-2 py-0.5 text-xs text-muted">
                        {t(MCP_PERMISSIONS[tier].label)}
                      </span>
                    )}
                  </div>
                  <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted">
                    <code className="font-mono break-all text-ink/70">{grant.clientId}</code>
                    <span className="break-all">{grant.resource}</span>
                    <span>{t('tokens.metaCreated', { date: formatDate(grant.createdAtUtc) })}</span>
                  </div>
                </div>

                <button
                  type="button"
                  className="btn btn--text text-error hover:bg-error/10"
                  onClick={() => {
                    revokeMutation.reset();
                    setRevokeTarget(grant);
                  }}
                >
                  {t('tokens.revoke')}
                </button>
              </li>
            );
          })}
        </ul>
      )}

      {revokeTarget !== null && (
        <ConfirmModal
          title={t('oauth.confirmRevokeTitle')}
          body={t('oauth.confirmRevokeBody', { name: revokeTarget.clientName })}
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
          onConfirm={() => revokeMutation.mutate(revokeTarget.sessionId)}
        />
      )}
    </section>
  );
}
