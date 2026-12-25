import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import { NotebookFormModal } from '@core/notebooks/NotebookFormModal';
import { NotebookPanel, type PanelMode } from '@core/notebooks/NotebookPanel';
import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';
import { SearchModal } from '@core/search/SearchModal';
import type { SearchNoteHit } from '@core/search/search-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { PageMoveDialog } from './PageMoveDialog';
import { PageSlugDialog } from './PageSlugDialog';
import { PageTrashModal } from './PageTrashModal';

export interface TrashConfirmState {
  id: string;
  title: string;
  descendantCount: number;
}

interface WorkspaceDialogsProps {
  notebook: NotebookRead;
  accessCode: string | null;
  codeEpoch: number;
  isAuthenticated: boolean;
  tree: PageTreeNode[];

  pendingNavHref: string | null;
  onCancelPendingNav: () => void;
  onConfirmPendingNav: () => void;

  searchModalOpen: boolean;
  onSelectSearchHit: (hit: SearchNoteHit) => void;
  onCloseSearchModal: () => void;

  slugDialogNode: PageTreeNode | null;
  slugPending: boolean;
  slugError: unknown;
  onSubmitSlug: (payload: { pageId: string; slug: string }) => void;
  onCloseSlugDialog: () => void;

  moveDialogNode: PageTreeNode | null;
  movePending: boolean;
  onMovePage: (id: string, payload: MovePageRequest) => void;
  onCloseMoveDialog: () => void;

  notebookEditOpen: boolean;
  updateNotebookPending: boolean;
  updateNotebookError: unknown;
  onSubmitNotebookEdit: (payload: {
    title: string;
    description: string | null;
    icon: string | null;
  }) => void;
  onReloadNotebookEdit: () => void;
  onCloseNotebookEdit: () => void;

  notebookPanelMode: PanelMode | null;
  onCloseNotebookPanel: () => void;
  onNotebookChanged: () => void;
  onNotebookRenamed: (nextSlug: string) => void;

  confirmPublishNotebook: boolean;
  visibilityPending: boolean;
  onCancelPublishNotebook: () => void;
  onConfirmPublishNotebook: () => void;

  confirmTrashNotebook: boolean;
  trashNotebookPending: boolean;
  onCancelTrashNotebook: () => void;
  onConfirmTrashNotebook: () => void;

  trashConfirmState: TrashConfirmState | null;
  trashPagePending: boolean;
  onCancelTrashPage: () => void;
  onConfirmTrashPage: (pageId: string) => void;

  trashOpen: boolean;
  onCloseTrashModal: () => void;
  onTrashRestored: () => void;
}

export function WorkspaceDialogs({
  notebook,
  accessCode,
  codeEpoch,
  isAuthenticated,
  tree,
  pendingNavHref,
  onCancelPendingNav,
  onConfirmPendingNav,
  searchModalOpen,
  onSelectSearchHit,
  onCloseSearchModal,
  slugDialogNode,
  slugPending,
  slugError,
  onSubmitSlug,
  onCloseSlugDialog,
  moveDialogNode,
  movePending,
  onMovePage,
  onCloseMoveDialog,
  notebookEditOpen,
  updateNotebookPending,
  updateNotebookError,
  onSubmitNotebookEdit,
  onReloadNotebookEdit,
  onCloseNotebookEdit,
  notebookPanelMode,
  onCloseNotebookPanel,
  onNotebookChanged,
  onNotebookRenamed,
  confirmPublishNotebook,
  visibilityPending,
  onCancelPublishNotebook,
  onConfirmPublishNotebook,
  confirmTrashNotebook,
  trashNotebookPending,
  onCancelTrashNotebook,
  onConfirmTrashNotebook,
  trashConfirmState,
  trashPagePending,
  onCancelTrashPage,
  onConfirmTrashPage,
  trashOpen,
  onCloseTrashModal,
  onTrashRestored,
}: WorkspaceDialogsProps) {
  const t = useTranslator();

  return (
    <>
      {pendingNavHref && (
        <ConfirmModal
          title={t('editor.unsavedTitle')}
          body={t('editor.unsavedBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.discard')}
          confirmTone="danger"
          onCancel={onCancelPendingNav}
          onConfirm={onConfirmPendingNav}
        />
      )}

      {searchModalOpen && (
        <SearchModal
          currentNotebook={{ id: notebook.id, title: notebook.title }}
          accessCode={accessCode}
          codeEpoch={codeEpoch}
          canSearchAll={isAuthenticated}
          onSelectHit={onSelectSearchHit}
          onClose={onCloseSearchModal}
        />
      )}

      {slugDialogNode && (
        <PageSlugDialog
          key={slugDialogNode.id}
          pageId={slugDialogNode.id}
          title={slugDialogNode.title}
          initialSlug={slugDialogNode.slug}
          pending={slugPending}
          error={slugError}
          onSubmit={onSubmitSlug}
          onClose={onCloseSlugDialog}
        />
      )}

      {moveDialogNode && (
        <PageMoveDialog
          key={moveDialogNode.id}
          page={moveDialogNode}
          tree={tree}
          pending={movePending}
          onMove={onMovePage}
          onClose={onCloseMoveDialog}
        />
      )}

      {notebookEditOpen && (
        <NotebookFormModal
          key={`edit-${notebook.id}`}
          mode="edit"
          initialTitle={notebook.title}
          initialDescription={notebook.description ?? ''}
          initialIcon={notebook.icon ?? ''}
          pending={updateNotebookPending}
          error={updateNotebookError}
          onSubmit={onSubmitNotebookEdit}
          onReload={onReloadNotebookEdit}
          onClose={onCloseNotebookEdit}
        />
      )}

      {notebookPanelMode && (
        <NotebookPanel
          key={`${notebook.id}-${notebookPanelMode}`}
          notebook={notebook}
          mode={notebookPanelMode}
          onClose={onCloseNotebookPanel}
          onChanged={onNotebookChanged}
          onRenamed={onNotebookRenamed}
        />
      )}

      {confirmPublishNotebook && (
        <ConfirmModal
          title={t('notebooks.publishTitle')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmPublish')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.publishAction')}
          pending={visibilityPending}
          onCancel={onCancelPublishNotebook}
          onConfirm={onConfirmPublishNotebook}
        />
      )}

      {confirmTrashNotebook && (
        <ConfirmModal
          title={t('notebooks.trash')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmTrash')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={trashNotebookPending}
          onCancel={onCancelTrashNotebook}
          onConfirm={onConfirmTrashNotebook}
        />
      )}

      {trashConfirmState && (
        <ConfirmModal
          title={t('pages.trash')}
          subtitle={trashConfirmState.title}
          body={
            <p className="text-sm text-ink">
              {trashConfirmState.descendantCount === 1
                ? t('pages.confirmTrashBranchOne')
                : t('pages.confirmTrashBranch', { count: trashConfirmState.descendantCount })}
            </p>
          }
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={trashPagePending}
          onCancel={onCancelTrashPage}
          onConfirm={() => onConfirmTrashPage(trashConfirmState.id)}
        />
      )}

      {trashOpen && (
        <PageTrashModal
          notebookId={notebook.id}
          notebookTitle={notebook.title}
          onClose={onCloseTrashModal}
          onRestored={onTrashRestored}
        />
      )}
    </>
  );
}
