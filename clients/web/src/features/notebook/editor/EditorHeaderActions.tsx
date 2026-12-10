import { useTranslator } from '@core/i18n/translator';

export interface EditorHeaderActionsProps {
  isEditing: boolean;
  canEdit: boolean;
  saving: boolean;
  exporting: boolean;
  menuOpen: boolean;
  onStartEditing: () => void;
  onCancel: () => void;
  onSave: () => void;
  onToggleMenu: () => void;
  onOpenImport: () => void;
  onExportMarkdown: () => void;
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
  onExportMarkdown,
}: EditorHeaderActionsProps) {
  const t = useTranslator();

  return (
    <div className="flex shrink-0 items-center gap-1">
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
                role="menu"
                className="menu-pop absolute top-10 right-0 z-30 w-48 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
              >
                {canEdit && (
                  <button
                    type="button"
                    role="menuitem"
                    onClick={onOpenImport}
                    className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                  >
                    {t('editor.importMarkdown')}
                  </button>
                )}
                <button
                  type="button"
                  role="menuitem"
                  onClick={onExportMarkdown}
                  className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                >
                  {t('editor.exportMarkdown')}
                </button>
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
