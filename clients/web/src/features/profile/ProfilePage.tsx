import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { useTranslator } from '@core/i18n/translator';
import { mediaApi } from '@core/media/media-api';

const MEDIA_QUOTA_QUERY_KEY = ['media-quota'] as const;

function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) {
    return '0 B';
  }
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  let value = bytes;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit += 1;
  }
  return `${value.toFixed(unit === 0 ? 0 : 1)} ${units[unit]}`;
}

export function ProfilePage() {
  const t = useTranslator();
  const { user } = useAuth();

  const quotaQuery = useQuery({
    queryKey: [...MEDIA_QUOTA_QUERY_KEY, user?.id],
    queryFn: () => mediaApi.quota(),
  });

  const quota = quotaQuery.data;
  const usagePercent =
    quota && quota.maxTotalBytes > 0
      ? Math.min(100, Math.round((quota.usedBytes / quota.maxTotalBytes) * 100))
      : 0;

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-1 flex-col gap-6 px-4 py-6 sm:px-6">
      <div className="flex flex-col gap-1">
        <Link to="/" className="text-xs font-medium text-muted transition-colors hover:text-ink">
          ← {t('tokens.backHome')}
        </Link>
        <h1 className="text-2xl font-semibold tracking-tight text-ink">{t('profile.title')}</h1>
        <p className="text-sm text-muted">{t('profile.subtitle')}</p>
      </div>

      <section className="flex flex-col gap-4 rounded-2xl border border-line-strong/30 bg-card p-5">
        <h2 className="text-base font-semibold text-ink">{t('profile.accountTitle')}</h2>
        <dl className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div className="flex flex-col gap-0.5">
            <dt className="text-xs font-medium text-muted">{t('profile.displayName')}</dt>
            <dd className="text-sm font-medium text-ink">{user?.displayName ?? '—'}</dd>
          </div>
          <div className="flex flex-col gap-0.5">
            <dt className="text-xs font-medium text-muted">{t('profile.userName')}</dt>
            <dd className="font-mono text-sm text-ink">@{user?.userName ?? '—'}</dd>
          </div>
          <div className="flex flex-col gap-0.5">
            <dt className="text-xs font-medium text-muted">{t('profile.email')}</dt>
            <dd className="text-sm text-ink">{user?.email ?? '—'}</dd>
          </div>
        </dl>
      </section>

      <section className="flex flex-col gap-4 rounded-2xl border border-line-strong/30 bg-card p-5">
        <h2 className="text-base font-semibold text-ink">{t('profile.serverStorageTitle')}</h2>
        {quota ? (
          <>
            <div className="h-2.5 w-full overflow-hidden rounded-full bg-ink/10">
              <div
                className={`h-full rounded-full transition-all ${usagePercent >= 90 ? 'bg-danger' : 'bg-primary'}`}
                style={{ width: `${usagePercent}%` }}
              />
            </div>
            <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <div className="flex flex-col gap-0.5">
                <dt className="text-xs font-medium text-muted">{t('profile.usedStorage')}</dt>
                <dd className="text-sm font-medium text-ink">
                  {formatBytes(quota.usedBytes)} ({usagePercent}%)
                </dd>
              </div>
              <div className="flex flex-col gap-0.5">
                <dt className="text-xs font-medium text-muted">{t('profile.totalQuota')}</dt>
                <dd className="text-sm font-medium text-ink">{formatBytes(quota.maxTotalBytes)}</dd>
              </div>
              <div className="flex flex-col gap-0.5">
                <dt className="text-xs font-medium text-muted">{t('profile.remainingQuota')}</dt>
                <dd className="text-sm font-medium text-ink">{formatBytes(quota.remainingBytes)}</dd>
              </div>
              <div className="flex flex-col gap-0.5">
                <dt className="text-xs font-medium text-muted">{t('profile.maxFileSizeLabel')}</dt>
                <dd className="text-sm font-medium text-ink">{formatBytes(quota.maxFileSizeBytes)}</dd>
              </div>
            </dl>
          </>
        ) : quotaQuery.isError ? (
          <div className="flex items-center gap-3" role="alert">
            <p className="text-xs text-danger">{t('profile.quotaError')}</p>
            <button
              type="button"
              className="btn btn--tonal h-7 px-2.5 text-xs"
              disabled={quotaQuery.isFetching}
              onClick={() => void quotaQuery.refetch()}
            >
              {t('notebooks.retry')}
            </button>
          </div>
        ) : (
          <p className="text-xs text-muted">{t('profile.loadingQuota')}</p>
        )}
      </section>
    </div>
  );
}
