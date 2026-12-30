import { useId, useRef, type ReactNode } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { CloseIcon } from './icons';
import { useNativeDialog } from './use-native-dialog';

export interface ModalProps {
  title: string;
  subtitle?: string | null;
  onClose: () => void;
  dismissible?: boolean;
  children: ReactNode;
}

export function Modal({
  title,
  subtitle = null,
  onClose,
  dismissible = true,
  children,
}: ModalProps) {
  const t = useTranslator();
  const titleId = useId();
  const bodyRef = useRef<HTMLDivElement>(null);

  const { dialogProps } = useNativeDialog({
    onClose,
    dismissible,
    getInitialFocus: (dialog) =>
      dialog.querySelector<HTMLElement>('[data-autofocus], [autofocus]') ??
      bodyRef.current?.querySelector<HTMLElement>(
        'input:not([disabled]), textarea:not([disabled]), select:not([disabled]), button:not([disabled]), [tabindex]:not([tabindex="-1"])',
      ),
  });

  return (
    <dialog
      {...dialogProps}
      aria-labelledby={titleId}
      className="m-auto max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-lg overflow-visible bg-transparent p-0"
    >
      <div className="rounded-3xl bg-linear-to-br from-brand-1/45 via-brand-2/30 to-brand-3/45 p-px shadow-[0_28px_60px_-32px_rgba(91,75,214,0.55)]">
        <div className="flex max-h-[calc(100dvh-2rem-2px)] flex-col gap-4 rounded-[23px] bg-elevated p-5 backdrop-blur-md">
          <div className="flex shrink-0 items-start gap-3">
            <div className="min-w-0 flex-1">
              <h1 id={titleId} className="text-lg font-semibold tracking-tight text-ink">
                {title}
              </h1>
              {subtitle && <p className="truncate text-xs text-muted">{subtitle}</p>}
            </div>
            <button
              className="btn btn--icon"
              type="button"
              disabled={!dismissible}
              onClick={onClose}
              aria-label={t('notebooks.close')}
            >
              <CloseIcon className="h-4 w-4" />
            </button>
          </div>

          <div ref={bodyRef} className="min-h-0 flex-1 overflow-y-auto">
            {children}
          </div>
        </div>
      </div>
    </dialog>
  );
}
