import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';

export interface IntegrationsPageProps {
  children: ReactNode;
}

export function IntegrationsPage({ children }: IntegrationsPageProps) {
  const t = useTranslator();

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-1 flex-col gap-6 px-4 py-6 sm:px-6">
      <div className="flex flex-col gap-1">
        <Link to="/" className="text-xs font-medium text-muted transition-colors hover:text-ink">
          ← {t('tokens.backHome')}
        </Link>
        <h1 className="text-2xl font-semibold tracking-tight text-ink">{t('header.tokens')}</h1>
      </div>

      {children}
    </div>
  );
}
