import { useEffect, useId, useRef, type ReactNode } from 'react';
import { useTranslator } from '@core/i18n/translator';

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
  const dialogRef = useRef<HTMLDialogElement>(null);
  const bodyRef = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  const ignoreCloseRef = useRef(false);

  useEffect(() => {
    onCloseRef.current = onClose;
  });

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    const previousFocus =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;

    ignoreCloseRef.current = false;
    if (!dialog.open) {
      dialog.showModal();
    }

    const autoTarget =
      dialog.querySelector<HTMLElement>('[data-autofocus], [autofocus]') ??
      bodyRef.current?.querySelector<HTMLElement>(
        'input:not([disabled]), textarea:not([disabled]), select:not([disabled]), button:not([disabled]), [tabindex]:not([tabindex="-1"])',
      );
    autoTarget?.focus();

    const restoreFocus = () => {
      if (previousFocus?.isConnected) {
        previousFocus.focus();
      }
    };

    if ('closedBy' in HTMLDialogElement.prototype) {
      return () => {
        if (dialog.open) {
          ignoreCloseRef.current = true;
          dialog.close();
        }
        restoreFocus();
      };
    }

    const isOutside = (event: PointerEvent) => {
      const rect = dialog.getBoundingClientRect();
      return (
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom
      );
    };

    let pressedOutside = false;
    const onPointerDown = (event: PointerEvent) => {
      pressedOutside = isOutside(event);
    };
    const onPointerUp = (event: PointerEvent) => {
      if (pressedOutside && isOutside(event) && dialog.getAttribute('closedby') !== 'none') {
        dialog.close();
      }
      pressedOutside = false;
    };

    dialog.addEventListener('pointerdown', onPointerDown);
    dialog.addEventListener('pointerup', onPointerUp);

    return () => {
      dialog.removeEventListener('pointerdown', onPointerDown);
      dialog.removeEventListener('pointerup', onPointerUp);
      if (dialog.open) {
        ignoreCloseRef.current = true;
        dialog.close();
      }
      restoreFocus();
    };
  }, []);

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault();
        if (dismissible) onCloseRef.current();
      }}
      onClose={(event) => {
        if (ignoreCloseRef.current || event.currentTarget.open) {
          return;
        }
        onCloseRef.current();
      }}
      className="m-auto max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-lg overflow-visible bg-transparent p-0"
      {...({ closedby: dismissible ? 'any' : 'none' } as Record<string, string>)}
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
              <svg
                className="h-4 w-4"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={2}
                strokeLinecap="round"
                aria-hidden="true"
              >
                <path d="M18 6 6 18M6 6l12 12" />
              </svg>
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
