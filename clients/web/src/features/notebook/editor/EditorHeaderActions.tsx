import { useRef, useState } from 'react';
import {
  EDITOR_FONT_SIZES,
  useEditorFontSizeStore,
  type EditorFontSize,
} from '@core/editor/editor-font-size-store';
import { useTranslator, type MessageKey } from '@core/i18n/translator';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';

const FONT_SIZE_LABELS: Record<EditorFontSize, MessageKey> = {
  sm: 'editor.fontSizeSm',
  md: 'editor.fontSizeMd',
  lg: 'editor.fontSizeLg',
  xl: 'editor.fontSizeXl',
};

export type PageFileFormat = 'markdown' | 'native';

export interface EditorHeaderState {
  isEditing: boolean;
  canEdit: boolean;
  saving: boolean;
  exporting: boolean;
  onStartEditing: () => void;
  onCancel: () => void;
  onSave: () => void;
  onOpenImport: (format: PageFileFormat) => void;
  onExport: (format: PageFileFormat) => void;
}

export interface EditorHeaderActionsProps extends EditorHeaderState {
  menuOpen: boolean;
  onToggleMenu: () => void;
}

export function EditorFontSizeButton() {
  const t = useTranslator();
  const containerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const fontSize = useEditorFontSizeStore((s) => s.fontSize);
  const setFontSize = useEditorFontSizeStore((s) => s.setFontSize);

  const closeAndFocusTrigger = () => {
    setOpen(false);
    triggerRef.current?.focus();
  };

  useDismissibleMenu(open, () => setOpen(false), containerRef);

  return (
    <div className="relative" ref={containerRef}>
      <button
        ref={triggerRef}
        type="button"
        className="btn btn--icon h-8 w-8 font-serif text-xs font-semibold"
        aria-label={t('editor.fontSize')}
        title={t('editor.fontSize')}
        aria-expanded={open}
        aria-haspopup="menu"
        onClick={() => setOpen((prev) => !prev)}
      >
        Aa
      </button>

      {open && (
        <div
          ref={menuRef}
          role="menu"
          aria-label={t('editor.fontSize')}
          onKeyDown={(event) => handleMenuKeyDown(event, menuRef, closeAndFocusTrigger)}
          className="menu-pop absolute top-10 right-0 z-30 w-40 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
        >
          <div className="px-2.5 py-1 text-[11px] font-medium text-muted">
            {t('editor.fontSize')}
          </div>
          {EDITOR_FONT_SIZES.map((size) => {
            const active = fontSize === size;
            return (
              <button
                key={size}
                type="button"
                role="menuitemradio"
                aria-checked={active}
                onClick={() => setFontSize(size)}
                className={`flex w-full cursor-pointer items-center justify-between gap-2 rounded-xl px-2.5 py-2 text-left text-xs whitespace-nowrap transition-colors ${
                  active ? 'bg-primary/12 font-medium text-primary' : 'text-ink hover:bg-ink/6'
                }`}
              >
                <span>{t(FONT_SIZE_LABELS[size])}</span>
                {active && (
                  <svg
                    className="h-3.5 w-3.5 shrink-0"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={2.2}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d="m5 13 4 4L19 7" />
                  </svg>
                )}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}

export function EditorHeaderActions({
  isEditing,
  canEdit,
  saving,
  exporting,
  menuOpen,
  onStartEditing,
  onCancel,
  onSave,
  onToggleMenu,
  onOpenImport,
  onExport,
}: EditorHeaderActionsProps) {
  const t = useTranslator();
  const menuRef = useRef<HTMLDivElement>(null);

  return (
    <div className="flex shrink-0 items-center gap-1">
      <EditorFontSizeButton />

      {isEditing ? (
        <>
          <button
            type="button"
            className="btn btn--text h-8 px-2.5 text-xs"
            disabled={saving}
            onClick={onCancel}
          >
            {t('editor.cancel')}
          </button>
          <button
            type="button"
            className="btn btn--filled h-8 px-3 text-xs"
            disabled={saving}
            onClick={onSave}
          >
            {saving ? t('editor.saving') : t('editor.save')}
          </button>
        </>
      ) : (
        <>
          {canEdit && (
            <button
              type="button"
              className="btn btn--tonal h-8 px-3 text-xs"
              onClick={onStartEditing}
            >
              {t('editor.edit')}
            </button>
          )}

          <div className="relative" data-page-editor-menu>
            <button
              type="button"
              className="btn btn--icon h-8 w-8"
              aria-label={t('editor.moreActions')}
              aria-expanded={menuOpen}
              aria-haspopup="menu"
              disabled={exporting}
              onClick={onToggleMenu}
            >
              <svg className="h-4 w-4" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                <circle cx="5" cy="12" r="1.8" />
                <circle cx="12" cy="12" r="1.8" />
                <circle cx="19" cy="12" r="1.8" />
              </svg>
            </button>

            {menuOpen && (
              <div
                ref={menuRef}
                role="menu"
                onKeyDown={(event) => handleMenuKeyDown(event, menuRef, onToggleMenu)}
                className="menu-pop absolute top-10 right-0 z-30 w-48 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
              >
                {(['native', 'markdown'] as const).map((format) => (
                  <div
                    key={format}
                    role="group"
                    className="border-b border-line-strong/35 last:border-0"
                  >
                    {canEdit && (
                      <button
                        type="button"
                        role="menuitem"
                        onClick={() => onOpenImport(format)}
                        className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                      >
                        {t(format === 'native' ? 'editor.importNative' : 'editor.importMarkdown')}
                      </button>
                    )}
                    <button
                      type="button"
                      role="menuitem"
                      onClick={() => onExport(format)}
                      className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                    >
                      {t(format === 'native' ? 'editor.exportNative' : 'editor.exportMarkdown')}
                    </button>
                  </div>
                ))}
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
