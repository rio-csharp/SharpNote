import { useEffect, useRef } from 'react';
import { useTranslator } from '@core/i18n/translator';

export interface FootnotePopoverTarget {
  id: string;
  text: string;
  top: number;
  left: number;
}

export interface FootnotePopoverProps {
  target: FootnotePopoverTarget;
  onClose: () => void;
}

export function FootnotePopover({ target, onClose }: FootnotePopoverProps) {
  const t = useTranslator();
  const cardRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };
    const handlePointerDown = (event: MouseEvent) => {
      if (!(event.target instanceof Node)) {
        return;
      }
      if (cardRef.current?.contains(event.target)) {
        return;
      }
      if (event.target instanceof Element && event.target.closest('sup[data-footnote-ref]')) {
        return;
      }
      onClose();
    };

    window.addEventListener('keydown', handleKeyDown);
    document.addEventListener('mousedown', handlePointerDown);
    return () => {
      window.removeEventListener('keydown', handleKeyDown);
      document.removeEventListener('mousedown', handlePointerDown);
    };
  }, [onClose]);

  return (
    <div
      ref={cardRef}
      style={{ top: target.top, left: target.left }}
      onClick={(e) => e.stopPropagation()}
      role="dialog"
      aria-label={`${t('editor.blockFootnote')} ${target.id}`}
      className="menu-pop absolute z-30 flex w-80 max-w-[calc(100vw-2rem)] flex-col gap-2 rounded-2xl border border-line-strong/40 bg-elevated p-3.5 shadow-xl backdrop-blur-md"
    >
      <div className="flex items-center justify-between gap-2">
        <span className="truncate font-mono text-xs font-semibold text-primary">
          [^{target.id}]
        </span>
        <button
          type="button"
          aria-label={t('notebooks.close')}
          onClick={onClose}
          className="btn btn--icon h-7 w-7 text-xs text-muted"
        >
          ✕
        </button>
      </div>
      <p className="whitespace-pre-wrap text-xs leading-relaxed text-ink/90">{target.text}</p>
    </div>
  );
}
