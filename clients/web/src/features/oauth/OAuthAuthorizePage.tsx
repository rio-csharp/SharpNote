import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { oauthApi } from '@core/oauth/oauth-api';

function extractOrigin(url: string): string {
  try {
    return new URL(url).origin;
  } catch {
    return url;
  }
}

export function OAuthAuthorizePage() {
  const t = useTranslator();
  const { user } = useAuth();
  const [searchParams] = useSearchParams();
  const [pendingDecision, setPendingDecision] = useState<'allow' | 'deny' | null>(null);

  const rawSearch = searchParams.toString();

  const contextQuery = useQuery({
    queryKey: ['oauth-authorize-context', rawSearch],
    queryFn: () => oauthApi.getContext(rawSearch),
    retry: false,
  });

  const decisionMutation = useMutation({
    mutationFn: (approve: boolean) => {
      setPendingDecision(approve ? 'allow' : 'deny');
      return oauthApi.approve({
        clientId: searchParams.get('client_id') ?? '',
        redirectUri: searchParams.get('redirect_uri') ?? '',
        responseType: searchParams.get('response_type') ?? 'code',
        scope: searchParams.get('scope'),
        state: searchParams.get('state'),
        codeChallenge: searchParams.get('code_challenge') ?? '',
        codeChallengeMethod: searchParams.get('code_challenge_method') ?? 'S256',
        resource: searchParams.get('resource'),
        approve,
      });
    },
    onSuccess: (response) => {
      window.location.assign(response.redirectUrl);
    },
    onError: () => {
      setPendingDecision(null);
    },
  });

  const context = contextQuery.data;

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-10">
      <section className="flex flex-col gap-5 rounded-2xl border border-line/70 bg-elevated/90 p-6 shadow-sm">
        <div className="flex flex-col gap-1">
          <h1 className="text-xl font-semibold tracking-tight text-ink">{t('oauth.title')}</h1>
          {user && (
            <p className="text-xs text-muted">
              {t('oauth.signedInAs', { name: `${user.displayName} (@${user.userName})` })}
            </p>
          )}
        </div>

        {contextQuery.isPending ? (
          <p className="text-sm text-muted">{t('oauth.loading')}</p>
        ) : contextQuery.isError ? (
          <div className="flex flex-col gap-3">
            <p className="rounded-xl border border-danger/30 bg-danger/5 p-3 text-sm text-danger" role="alert">
              {describeProblem(contextQuery.error, t).message}
            </p>
            <Link to="/" className="btn btn--tonal self-start">
              {t('tokens.backHome')}
            </Link>
          </div>
        ) : (
          context && (
            <>
              <p className="text-sm text-ink">
                {t('oauth.requestingAccess', { client: context.clientName })}
              </p>

              <div className="flex flex-col gap-2 rounded-xl border border-line/60 bg-ink/3 p-3.5">
                <span className="text-xs font-medium text-muted">{t('oauth.permissionsTitle')}</span>
                <ul className="flex flex-col gap-1.5 text-sm text-ink">
                  {context.scopes.includes('mcp:read') && <li>• {t('oauth.scopeRead')}</li>}
                  {context.scopes.includes('mcp:write') && <li>• {t('oauth.scopeWrite')}</li>}
                </ul>
              </div>

              <p className="text-xs text-muted">
                {t('oauth.redirectHint', { origin: extractOrigin(context.redirectUri) })}
              </p>

              {decisionMutation.isError && (
                <p className="text-xs text-danger" role="alert">
                  {describeProblem(decisionMutation.error, t).message}
                </p>
              )}

              <div className="flex justify-end gap-2">
                <button
                  type="button"
                  className="btn btn--text"
                  disabled={decisionMutation.isPending}
                  onClick={() => decisionMutation.mutate(false)}
                >
                  {pendingDecision === 'deny' ? t('oauth.denying') : t('oauth.deny')}
                </button>
                <button
                  type="button"
                  className="btn btn--filled"
                  disabled={decisionMutation.isPending}
                  onClick={() => decisionMutation.mutate(true)}
                >
                  {pendingDecision === 'allow' ? t('oauth.allowing') : t('oauth.allow')}
                </button>
              </div>
            </>
          )
        )}
      </section>
    </div>
  );
}
