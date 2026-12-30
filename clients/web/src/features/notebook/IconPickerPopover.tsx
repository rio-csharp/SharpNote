import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { useTranslator } from '@core/i18n/translator';
import { EmojiPicker } from '@core/ui/EmojiPicker';
import { PageFileIcon } from '@core/ui/icons';

const ICON_POPOVER_WIDTH = 356;
const ICON_POPOVER_FALLBACK_HEIGHT = 410;
const ICON_POPOVER_MARGIN = 8;

export interface IconPickerPopoverProps {
  anchorRef: RefObject<HTMLButtonElement | null>;
  initialIcon: string;
  onSave: (icon: string | null) => void;
  onCancel: () => void;
}

export function IconPickerPopover({
  anchorRef,
  initialIcon,
  onSave,
  onCancel,
}: IconPickerPopoverProps) {
  const t = useTranslator();
  const popoverRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const [iconDraft, setIconDraft] = useState(initialIcon);
  const [position, setPosition] = useState<{ top: number; left: number } | null>(null);
  const composingRef = useRef(false);
  const onCancelRef = useRef(onCancel);

  useEffect(() => {
    onCancelRef.current = onCancel;
  });

  useLayoutEffect(() => {
    function updatePosition(): void {
      const anchor = anchorRef.current;
      if (!anchor) {
        return;
      }
      const rect = anchor.getBoundingClientRect();
      const measuredHeight = popoverRef.current?.offsetHeight ?? 0;
      const popoverHeight = measuredHeight > 0 ? measuredHeight : ICON_POPOVER_FALLBACK_HEIGHT;
      const popoverWidth = Math.min(ICON_POPOVER_WIDTH, window.innerWidth - ICON_POPOVER_MARGIN * 2);

      const left = Math.min(
        Math.max(ICON_POPOVER_MARGIN, rect.left),
        Math.max(ICON_POPOVER_MARGIN, window.innerWidth - popoverWidth - ICON_POPOVER_MARGIN),
      );

      const spaceBelow = window.innerHeight - rect.bottom - ICON_POPOVER_MARGIN;
      const top =
        spaceBelow >= popoverHeight || rect.top < popoverHeight + ICON_POPOVER_MARGIN
          ? Math.min(
              rect.bottom + 6,
              Math.max(ICON_POPOVER_MARGIN, window.innerHeight - popoverHeight - ICON_POPOVER_MARGIN),
            )
          : Math.max(ICON_POPOVER_MARGIN, rect.top - popoverHeight - 6);

      setPosition((prev) => (prev?.top === top && prev.left === left ? prev : { top, left }));
    }

    function handleScroll(event: Event): void {
      if (popoverRef.current?.contains(event.target as Node | null)) {
        return;
      }
      updatePosition();
    }

    updatePosition();
    let resizeObserver: ResizeObserver | null = null;
    if (typeof ResizeObserver !== 'undefined' && popoverRef.current) {
      resizeObserver = new ResizeObserver(updatePosition);
      resizeObserver.observe(popoverRef.current);
    }
    window.addEventListener('resize', updatePosition);
    window.addEventListener('scroll', handleScroll, true);
    return () => {
      resizeObserver?.disconnect();
      window.removeEventListener('resize', updatePosition);
      window.removeEventListener('scroll', handleScroll, true);
    };
  }, [anchorRef]);

  useEffect(() => {
    inputRef.current?.focus();
    inputRef.current?.select();
  }, []);

  useEffect(() => {
    function onPointerDown(event: PointerEvent): void {
      const target = event.target as Node | null;
      if (!target) {
        return;
      }
      if (popoverRef.current?.contains(target) || anchorRef.current?.contains(target)) {
        return;
      }
      onCancelRef.current();
    }

    function onKeyDown(event: globalThis.KeyboardEvent): void {
      if (event.key !== 'Escape' || event.defaultPrevented) {
        return;
      }
      event.preventDefault();
      event.stopPropagation();
      onCancelRef.current();
      anchorRef.current?.focus();
    }

    document.addEventListener('pointerdown', onPointerDown, true);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('pointerdown', onPointerDown, true);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [anchorRef]);

  function handleCancel(): void {
    onCancel();
    anchorRef.current?.focus();
  }

  function handleSave(icon: string | null): void {
    onSave(icon);
    anchorRef.current?.focus();
  }

  function submit(): void {
    if (composingRef.current) {
      return;
    }
    handleSave(iconDraft.trim() || null);
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>): void {
    if (event.nativeEvent.isComposing || composingRef.current || event.keyCode === 229) {
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      submit();
    } else if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      handleCancel();
    }
  }

  const content = (
    <div
      ref={popoverRef}
      role="dialog"
      aria-label={t('pages.icon')}
      style={
        position
          ? { top: `${position.top}px`, left: `${position.left}px` }
          : { top: '-9999px', left: '-9999px' }
      }
      className="menu-pop fixed z-50 flex w-[22.25rem] max-w-[calc(100vw-1rem)] flex-col gap-2.5 rounded-2xl border border-line-strong/40 bg-elevated p-3 shadow-xl backdrop-blur-md"
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          submit();
        }}
        className="flex items-center gap-1.5"
      >
        <input
          ref={inputRef}
          type="text"
          value={iconDraft}
          placeholder={t('pages.iconPlaceholder')}
          aria-label={t('pages.iconPlaceholder')}
          onChange={(event) => setIconDraft(event.target.value)}
          onCompositionStart={() => {
            composingRef.current = true;
          }}
          onCompositionEnd={() => {
            composingRef.current = false;
          }}
          onKeyDown={handleKeyDown}
          className="h-8 min-w-0 flex-1 rounded-xl border border-line-strong/45 bg-surface-soft px-2.5 text-sm text-ink transition-colors outline-none placeholder:text-muted hover:border-primary/50 focus:border-primary focus:bg-card focus:ring-2 focus:ring-primary/20"
        />
        <button
          type="button"
          onClick={handleCancel}
          className="btn btn--text h-8 shrink-0 px-2 text-xs"
        >
          {t('notebooks.cancel')}
        </button>
        <button type="submit" className="btn btn--filled h-8 shrink-0 px-3 text-xs">
          {t('pages.iconSave')}
        </button>
      </form>
      <EmojiPicker embedded selected={iconDraft} onSelect={(emoji) => handleSave(emoji)} />
      {initialIcon && (
        <div className="border-t border-ink/8 pt-2">
          <button
            type="button"
            onClick={() => handleSave(null)}
            className="flex w-full cursor-pointer items-center justify-center gap-1.5 rounded-xl bg-ink/4 px-2.5 py-1.5 text-xs font-medium text-muted transition-colors hover:bg-error-soft hover:text-on-error-soft"
          >
            <PageFileIcon className="h-3.5 w-3.5 shrink-0" />
            <span>{t('pages.iconClear')}</span>
          </button>
        </div>
      )}
    </div>
  );

  return createPortal(content, document.body);
}
