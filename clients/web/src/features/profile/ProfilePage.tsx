import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import type { UserStorageConfigResponse } from '@core/api';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { mediaApi } from '@core/media/media-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { vaultApi } from '@core/vault/vault-api';

const STORAGE_CONFIG_QUERY_KEY = ['user-storage-config'] as const;
const MEDIA_QUOTA_QUERY_KEY = ['media-quota'] as const;
const VAULT_STATUS_QUERY_KEY = ['user-vault-status'] as const;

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

function S3StorageForm({
  initial,
  vaultUnlocked,
  savedNotice,
  onSaved,
  onResetNotice,
}: {
  initial: UserStorageConfigResponse | undefined;
  vaultUnlocked: boolean;
  savedNotice: boolean;
  onSaved: () => void;
  onResetNotice: () => void;
}) {
  const t = useTranslator();
  const queryClient = useQueryClient();

  const [enabled, setEnabled] = useState(initial?.enabled ?? false);
  const [endpoint, setEndpoint] = useState(initial?.endpoint ?? '');
  const [region, setRegion] = useState(initial?.region ?? 'auto');
  const [bucket, setBucket] = useState(initial?.bucket ?? '');
  const [accessKeyId, setAccessKeyId] = useState(initial?.accessKeyId ?? '');
  const [secretAccessKey, setSecretAccessKey] = useState('');
  const [publicBaseUrl, setPublicBaseUrl] = useState(initial?.publicBaseUrl ?? '');
  const [forcePathStyle, setForcePathStyle] = useState(initial?.forcePathStyle ?? true);

  const saveMutation = useMutation({
    mutationFn: () =>
      mediaApi.updateStorageConfig({
        enabled,
        endpoint,
        region,
        bucket,
        accessKeyId,
        secretAccessKey: secretAccessKey.trim() || null,
        publicBaseUrl: publicBaseUrl.trim() || null,
        forcePathStyle,
      }),
    onSuccess: (updated) => {
      queryClient.setQueryData(STORAGE_CONFIG_QUERY_KEY, updated);
      setSecretAccessKey('');
      onSaved();
    },
  });

  const deleteMutation = useMutation({
    mutationFn: () => mediaApi.deleteStorageConfig(),
    onSuccess: () => {
      onResetNotice();
      void queryClient.invalidateQueries({ queryKey: STORAGE_CONFIG_QUERY_KEY });
    },
  });

  function handleSubmit(event: FormEvent): void {
    event.preventDefault();
    onResetNotice();
    saveMutation.mutate();
  }

  const requiresUnlockForSecret =
    !vaultUnlocked && (!initial?.hasSecretAccessKey || secretAccessKey.trim().length > 0);

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-3.5">
      {!vaultUnlocked && (
        <p className="rounded-xl border border-warning/35 bg-warning/10 px-3 py-2 text-xs text-ink">
          {t('profile.s3NeedsVault')}
        </p>
      )}

      <label className="flex cursor-pointer items-center gap-2 text-sm text-ink">
        <input
          type="checkbox"
          checked={enabled}
          onChange={(e) => setEnabled(e.target.checked)}
          className="h-4 w-4 accent-primary"
        />
        <span>{t('profile.s3Enabled')}</span>
      </label>

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-endpoint" className="text-xs font-medium text-muted">
            {t('profile.s3Endpoint')}
          </label>
          <input
            id="s3-endpoint"
            type="url"
            required
            value={endpoint}
            onChange={(e) => setEndpoint(e.target.value)}
            placeholder="https://<account>.r2.cloudflarestorage.com"
            className="text-input h-9 text-xs"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-region" className="text-xs font-medium text-muted">
            {t('profile.s3Region')}
          </label>
          <input
            id="s3-region"
            type="text"
            value={region}
            onChange={(e) => setRegion(e.target.value)}
            placeholder="auto"
            className="text-input h-9 text-xs"
          />
        </div>
      </div>

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-bucket" className="text-xs font-medium text-muted">
            {t('profile.s3Bucket')}
          </label>
          <input
            id="s3-bucket"
            type="text"
            required
            value={bucket}
            onChange={(e) => setBucket(e.target.value)}
            className="text-input h-9 text-xs"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-public-url" className="text-xs font-medium text-muted">
            {t('profile.s3PublicBaseUrl')}
          </label>
          <input
            id="s3-public-url"
            type="url"
            value={publicBaseUrl}
            onChange={(e) => setPublicBaseUrl(e.target.value)}
            placeholder="https://media.example.com"
            className="text-input h-9 text-xs"
          />
          <p className="text-[11px] leading-relaxed text-muted/80">
            {t('profile.s3PublicBaseUrlHint')}
          </p>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-access-key" className="text-xs font-medium text-muted">
            {t('profile.s3AccessKeyId')}
          </label>
          <input
            id="s3-access-key"
            type="text"
            required
            value={accessKeyId}
            onChange={(e) => setAccessKeyId(e.target.value)}
            className="text-input h-9 text-xs"
          />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="s3-secret-key" className="text-xs font-medium text-muted">
            {t('profile.s3SecretAccessKey')}
          </label>
          <input
            id="s3-secret-key"
            type="password"
            required={!initial?.hasSecretAccessKey}
            value={secretAccessKey}
            onChange={(e) => setSecretAccessKey(e.target.value)}
            placeholder={initial?.hasSecretAccessKey ? t('profile.s3SecretKeepHint') : ''}
            className="text-input h-9 text-xs"
          />
        </div>
      </div>

      <label className="flex cursor-pointer items-center gap-2 text-xs text-muted">
        <input
          type="checkbox"
          checked={forcePathStyle}
          onChange={(e) => setForcePathStyle(e.target.checked)}
          className="h-3.5 w-3.5 accent-primary"
        />
        <span>{t('profile.s3ForcePathStyle')}</span>
      </label>

      {saveMutation.error && (
        <p className="text-xs text-danger" role="alert">
          {describeProblem(saveMutation.error, t).message}
        </p>
      )}
      {savedNotice && <p className="text-xs text-success">{t('profile.s3Saved')}</p>}

      <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
        {initial?.hasSecretAccessKey ? (
          <button
            type="button"
            disabled={deleteMutation.isPending}
            onClick={() => deleteMutation.mutate()}
            className="btn btn--text text-xs text-danger"
          >
            {t('profile.s3Remove')}
          </button>
        ) : (
          <span />
        )}
        <button
          type="submit"
          disabled={saveMutation.isPending || requiresUnlockForSecret}
          className="btn btn--filled h-9 text-xs"
        >
          {saveMutation.isPending ? t('profile.s3Saving') : t('profile.s3Save')}
        </button>
      </div>
    </form>
  );
}

export function ProfilePage() {
  const t = useTranslator();
  const { user } = useAuth();
  const queryClient = useQueryClient();

  const [savedNotice, setSavedNotice] = useState(false);
  const [passphrase, setPassphrase] = useState('');
  const [confirmPassphrase, setConfirmPassphrase] = useState('');
  const [passphraseMismatch, setPassphraseMismatch] = useState(false);
  const [resetOpen, setResetOpen] = useState(false);

  const quotaQuery = useQuery({
    queryKey: MEDIA_QUOTA_QUERY_KEY,
    queryFn: () => mediaApi.quota(),
  });

  const vaultQuery = useQuery({
    queryKey: VAULT_STATUS_QUERY_KEY,
    queryFn: () => vaultApi.status(),
  });

  const configQuery = useQuery({
    queryKey: STORAGE_CONFIG_QUERY_KEY,
    queryFn: () => mediaApi.getStorageConfig(),
  });

  const setupVaultMutation = useMutation({
    mutationFn: (secret: string) => vaultApi.setup(secret),
    onSuccess: (status) => {
      queryClient.setQueryData(VAULT_STATUS_QUERY_KEY, status);
      setPassphrase('');
      setConfirmPassphrase('');
      setPassphraseMismatch(false);
    },
  });

  const unlockVaultMutation = useMutation({
    mutationFn: (secret: string) => vaultApi.unlock(secret),
    onSuccess: (status) => {
      queryClient.setQueryData(VAULT_STATUS_QUERY_KEY, status);
      setPassphrase('');
    },
  });

  const lockVaultMutation = useMutation({
    mutationFn: () => vaultApi.lock(),
    onSuccess: (status) => {
      queryClient.setQueryData(VAULT_STATUS_QUERY_KEY, status);
    },
  });

  const resetVaultMutation = useMutation({
    mutationFn: () => vaultApi.reset(),
    onSuccess: () => {
      setResetOpen(false);
      setPassphrase('');
      setConfirmPassphrase('');
      setSavedNotice(false);
      void queryClient.invalidateQueries({ queryKey: VAULT_STATUS_QUERY_KEY });
      void queryClient.invalidateQueries({ queryKey: STORAGE_CONFIG_QUERY_KEY });
    },
  });

  function handleVaultSubmit(event: FormEvent): void {
    event.preventDefault();
    if (!vaultQuery.data?.isConfigured) {
      if (passphrase !== confirmPassphrase) {
        setPassphraseMismatch(true);
        return;
      }
      setPassphraseMismatch(false);
      setupVaultMutation.mutate(passphrase);
    } else {
      unlockVaultMutation.mutate(passphrase);
    }
  }

  const quota = quotaQuery.data;
  const usagePercent =
    quota && quota.maxTotalBytes > 0
      ? Math.min(100, Math.round((quota.usedBytes / quota.maxTotalBytes) * 100))
      : 0;

  const vault = vaultQuery.data;
  const vaultUnlocked = Boolean(vault?.isConfigured && vault.isUnlocked);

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

      <section className="flex flex-col gap-3 rounded-2xl border border-line-strong/30 bg-card p-5">
        <h2 className="text-base font-semibold text-ink">{t('profile.serverStorageTitle')}</h2>
        {quota ? (
          <>
            <div className="h-2.5 w-full overflow-hidden rounded-full bg-ink/10">
              <div
                className={`h-full rounded-full transition-all ${usagePercent >= 90 ? 'bg-danger' : 'bg-primary'}`}
                style={{ width: `${usagePercent}%` }}
              />
            </div>
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
              <span>
                {formatBytes(quota.usedBytes)} / {formatBytes(quota.maxTotalBytes)} ({usagePercent}%)
              </span>
              <span>
                {t('profile.maxFileSize', { size: formatBytes(quota.maxFileSizeBytes) })}
              </span>
            </div>
          </>
        ) : (
          <p className="text-xs text-muted">{t('profile.loadingQuota')}</p>
        )}
      </section>

      <section className="flex flex-col gap-4 rounded-2xl border border-line-strong/30 bg-card p-5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-col gap-1">
            <h2 className="text-base font-semibold text-ink">{t('profile.vaultTitle')}</h2>
            <p className="text-xs text-muted">{t('profile.vaultSubtitle')}</p>
          </div>
          {vault && (
            <span
              className={`shrink-0 rounded-full px-2.5 py-0.5 text-xs font-medium ${
                vaultUnlocked
                  ? 'bg-success/15 text-success'
                  : vault.isConfigured
                    ? 'bg-warning/15 text-warning'
                    : 'bg-ink/8 text-muted'
              }`}
            >
              {vaultUnlocked
                ? t('profile.vaultStatusUnlocked')
                : vault.isConfigured
                  ? t('profile.vaultStatusLocked')
                  : t('profile.vaultStatusUnset')}
            </span>
          )}
        </div>

        {vaultUnlocked ? (
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={lockVaultMutation.isPending}
              onClick={() => lockVaultMutation.mutate()}
              className="btn btn--tonal h-8 text-xs"
            >
              {t('profile.vaultLock')}
            </button>
            <button
              type="button"
              onClick={() => setResetOpen(true)}
              className="btn btn--text h-8 text-xs text-danger"
            >
              {t('profile.vaultReset')}
            </button>
          </div>
        ) : (
          <form onSubmit={handleVaultSubmit} className="flex flex-col gap-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="flex flex-col gap-1">
                <label htmlFor="vault-pass" className="text-xs font-medium text-muted">
                  {t('profile.vaultPassphraseLabel')}
                </label>
                <input
                  id="vault-pass"
                  type="password"
                  required
                  minLength={8}
                  value={passphrase}
                  onChange={(e) => setPassphrase(e.target.value)}
                  className="text-input h-9 text-xs"
                />
              </div>
              {!vault?.isConfigured && (
                <div className="flex flex-col gap-1">
                  <label htmlFor="vault-confirm" className="text-xs font-medium text-muted">
                    {t('profile.vaultConfirmLabel')}
                  </label>
                  <input
                    id="vault-confirm"
                    type="password"
                    required
                    minLength={8}
                    value={confirmPassphrase}
                    onChange={(e) => setConfirmPassphrase(e.target.value)}
                    className="text-input h-9 text-xs"
                  />
                </div>
              )}
            </div>

            {!vault?.isConfigured && (
              <p className="text-xs text-muted">{t('profile.vaultWarning')}</p>
            )}
            {passphraseMismatch && (
              <p className="text-xs text-danger" role="alert">
                {t('profile.vaultMismatch')}
              </p>
            )}
            {(setupVaultMutation.error ?? unlockVaultMutation.error) && (
              <p className="text-xs text-danger" role="alert">
                {describeProblem(setupVaultMutation.error ?? unlockVaultMutation.error, t).message}
              </p>
            )}

            <div className="flex flex-wrap items-center justify-between gap-2">
              {vault?.isConfigured ? (
                <button
                  type="button"
                  onClick={() => setResetOpen(true)}
                  className="btn btn--text h-8 text-xs text-danger"
                >
                  {t('profile.vaultReset')}
                </button>
              ) : (
                <span />
              )}
              <button
                type="submit"
                disabled={setupVaultMutation.isPending || unlockVaultMutation.isPending}
                className="btn btn--filled h-9 text-xs"
              >
                {!vault?.isConfigured
                  ? setupVaultMutation.isPending
                    ? t('profile.vaultSettingUp')
                    : t('profile.vaultSetup')
                  : unlockVaultMutation.isPending
                    ? t('profile.vaultUnlocking')
                    : t('profile.vaultUnlock')}
              </button>
            </div>
          </form>
        )}
      </section>

      <section className="flex flex-col gap-4 rounded-2xl border border-line-strong/30 bg-card p-5">
        <div className="flex flex-col gap-1">
          <h2 className="text-base font-semibold text-ink">{t('profile.s3Title')}</h2>
          <p className="text-xs text-muted">{t('profile.s3Subtitle')}</p>
        </div>

        <S3StorageForm
          key={configQuery.data?.updatedAtUtc ?? 'empty'}
          initial={configQuery.data}
          vaultUnlocked={vaultUnlocked}
          savedNotice={savedNotice}
          onSaved={() => setSavedNotice(true)}
          onResetNotice={() => setSavedNotice(false)}
        />
      </section>

      {resetOpen && (
        <ConfirmModal
          title={t('profile.vaultResetTitle')}
          body={t('profile.vaultResetBody')}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('profile.vaultReset')}
          onCancel={() => setResetOpen(false)}
          onConfirm={() => resetVaultMutation.mutate()}
        />
      )}
    </div>
  );
}
