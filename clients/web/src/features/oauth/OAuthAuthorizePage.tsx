import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import type { PersonalAccessTokenScope } from '@core/api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { oauthApi } from '@core/oauth/oauth-api';
import {
  DEFAULT_MCP_TIER,
  MCP_PERMISSIONS,
  MCP_TIERS,
  toMcpScope,
} from '@core/permissions/mcp-permissions';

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
  const [selection, setSelection] = useState<{ requestKey: string; tier: PersonalAccessTokenScope }>();
  const [pendingDecision, setPendingDecision] = useState<'allow' | 'deny' | null>(null);

  const rawSearch = searchParams.toString();
  const requestKey = `${user?.id ?? ''}:${rawSearch}`;

  const contextQuery = useQuery({
    queryKey: ['oauth-authorize-context', user?.id ?? null, rawSearch],
    queryFn: () => oauthApi.getContext(rawSearch),
    retry: false,
  });

  const context = contextQuery.data;
  const availableTiers = MCP_TIERS.filter((tier) => context?.scopes.includes(toMcpScope(tier)));
  const selectedTier =
    selection?.requestKey === requestKey && availableTiers.includes(selection.tier)
      ? selection.tier
      : availableTiers.includes(DEFAULT_MCP_TIER)
        ? DEFAULT_MCP_TIER
        : availableTiers[0];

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
        approvedScope: approve && selectedTier ? toMcpScope(selectedTier) : null,
      });
    },
    onSuccess: (response) => {
      window.location.assign(response.redirectUrl);
    },
    onError: () => {
      setPendingDecision(null);
    },
  });

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-10">
      <section className="flex flex-col gap-5 rounded-2xl border border-line-strong/40 bg-elevated/90 p-6 shadow-sm">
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
            <p
              className="rounded-xl border border-error/30 bg-error/5 p-3 text-sm text-error"
              role="alert"
            >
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

              <p className="text-xs break-all text-muted">
                {t('oauth.resourceLabel', { resource: context.resource })}
              </p>

              {context.hasActiveGrant && (
                <p
                  className="rounded-xl border border-primary/35 bg-primary/8 p-3 text-xs text-ink"
                  role="note"
                >
                  {t('oauth.replaceGrantWarning')}
                </p>
              )}

              <fieldset
                className="flex flex-col gap-2 rounded-xl border border-line-strong/40 bg-ink/3 px-3.5 pb-3.5"
                disabled={decisionMutation.isPending}
              >
                <legend className="px-1 text-xs font-medium text-muted">
                  {t('oauth.permissionsTitle')}
                </legend>
                {availableTiers.map((tier) => (
                  <div key={tier} className="px-1 py-1 text-sm text-ink">
                    <label className="flex cursor-pointer items-center gap-2 font-medium">
                      <input
                        type="radio"
                        name="oauth-permission"
                        value={tier}
                        checked={selectedTier === tier}
                        aria-describedby={`oauth-permission-${tier}-description`}
                        onChange={() => setSelection({ requestKey, tier })}
                      />
                      {t(MCP_PERMISSIONS[tier].label)}
                    </label>
                    <p
                      id={`oauth-permission-${tier}-description`}
                      className="pl-5 text-xs text-muted"
                    >
                      {t(MCP_PERMISSIONS[tier].description)}
                    </p>
                  </div>
                ))}
              </fieldset>

              <p className="text-xs text-muted">
                {t('oauth.redirectHint', { origin: extractOrigin(context.redirectUri) })}
              </p>

              {decisionMutation.isError && (
                <p className="text-xs text-error" role="alert">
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
                  disabled={!selectedTier || decisionMutation.isPending}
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
