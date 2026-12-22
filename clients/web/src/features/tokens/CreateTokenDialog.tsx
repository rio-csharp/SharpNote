import { useMutation } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import type { PersonalAccessTokenScope } from '@core/api';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { DEFAULT_MCP_TIER, MCP_PERMISSIONS, MCP_TIERS } from '@core/permissions/mcp-permissions';
import { tokenApi } from '@core/tokens/token-api';
import { Modal } from '@core/ui/Modal';

const MAX_NAME_LENGTH = 100;

type ExpirationOption = '30d' | '90d' | '365d' | 'never';

function computeExpiresAtUtc(option: ExpirationOption): string | null {
  if (option === 'never') {
    return null;
  }

  const days = option === '30d' ? 30 : option === '90d' ? 90 : 365;
  return new Date(Date.now() + days * 24 * 60 * 60 * 1000).toISOString();
}

export interface CreateTokenDialogProps {
  onClose: () => void;
  onCreated: () => void;
}

export function CreateTokenDialog({ onClose, onCreated }: CreateTokenDialogProps) {
  const t = useTranslator();
  const [name, setName] = useState('');
  const [scope, setScope] = useState<PersonalAccessTokenScope>(DEFAULT_MCP_TIER);
  const [expiration, setExpiration] = useState<ExpirationOption>('90d');
  const [nameError, setNameError] = useState<string | null>(null);
  const [createdPlaintext, setCreatedPlaintext] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);

  const createMutation = useMutation({
    gcTime: 0,
    networkMode: 'always',
    mutationFn: async () => {
      const { plaintextToken } = await tokenApi.create({
        name: name.trim(),
        scope,
        expiresAtUtc: computeExpiresAtUtc(expiration),
      });
      setCreatedPlaintext(plaintextToken);
    },
    onSuccess: onCreated,
  });

  function handleSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    if (createMutation.isPending) return;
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

  async function handleCopy(): Promise<void> {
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

  return (
    <Modal
      title={createdPlaintext ? t('tokens.createdTitle') : t('tokens.new')}
      onClose={onClose}
      dismissible={!createMutation.isPending}
    >
      {createdPlaintext !== null ? (
        <div className="flex flex-col gap-4" aria-live="polite">
          <p className="text-sm text-muted">{t('tokens.createdWarning')}</p>
          <div className="flex flex-wrap items-center gap-2">
            <code className="min-w-0 flex-1 overflow-x-auto rounded-xl border border-line-strong/30 bg-elevated px-3 py-2 font-mono text-xs text-ink select-all">
              {createdPlaintext}
            </code>
            <button
              type="button"
              className="btn btn--tonal shrink-0"
              onClick={() => void handleCopy()}
            >
              {copied ? t('notebooks.copied') : t('notebooks.copy')}
            </button>
          </div>
          <div className="flex justify-end">
            <button type="button" className="btn btn--filled" onClick={onClose}>
              {t('notebooks.close')}
            </button>
          </div>
        </div>
      ) : (
        <form className="flex flex-col gap-4" onSubmit={handleSubmit} noValidate>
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
              {MCP_TIERS.map((tier) => (
                <option key={tier} value={tier}>
                  {t(MCP_PERMISSIONS[tier].label)}
                </option>
              ))}
            </select>
            <p className="text-xs text-muted">{t(MCP_PERMISSIONS[scope].description)}</p>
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
              onClick={onClose}
            >
              {t('notebooks.cancel')}
            </button>
            <button type="submit" className="btn btn--filled" disabled={createMutation.isPending}>
              {createMutation.isPending ? t('tokens.creating') : t('tokens.create')}
            </button>
          </div>
        </form>
      )}
    </Modal>
  );
}
