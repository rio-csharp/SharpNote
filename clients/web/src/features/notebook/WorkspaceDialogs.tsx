import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import { NotebookFormModal } from '@core/notebooks/NotebookFormModal';
import { NotebookPanel, type PanelMode } from '@core/notebooks/NotebookPanel';
import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';
import { SearchModal } from '@core/search/SearchModal';
import type { SearchNoteHit } from '@core/search/search-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { findNodeById } from './page-tree-utils';
import { PageMoveDialog } from './PageMoveDialog';
import { PageSlugDialog } from './PageSlugDialog';
import { PageTrashModal } from './PageTrashModal';

export interface TrashConfirmState {
  id: string;
  title: string;
  descendantCount: number;
}

export type WorkspaceDialogState =
  | null
  | { kind: 'pending-nav'; href: string; state: { revealBlockId?: string | null } | null }
  | { kind: 'search' }
  | { kind: 'slug'; node: PageTreeNode }
  | { kind: 'move'; pageId: string }
  | { kind: 'notebook-edit' }
  | { kind: 'notebook-panel'; mode: PanelMode }
  | { kind: 'confirm-publish' }
  | { kind: 'confirm-trash-notebook' }
  | { kind: 'confirm-trash-page'; target: TrashConfirmState }
  | { kind: 'trash-list' };

export interface WorkspaceDialogActions {
  onConfirmPendingNav: (href: string, state: { revealBlockId?: string | null } | null) => void;
  onSelectSearchHit: (hit: SearchNoteHit) => void;
  slugPending: boolean;
  slugError: unknown;
  onSubmitSlug: (payload: { pageId: string; slug: string }) => void;
  movePending: boolean;
  onMovePage: (id: string, payload: MovePageRequest) => void;
  updateNotebookPending: boolean;
  updateNotebookError: unknown;
  onSubmitNotebookEdit: (payload: {
    title: string;
    description: string | null;
    icon: string | null;
  }) => void;
  onReloadNotebookEdit: () => void;
  onNotebookChanged: () => void;
  onNotebookRenamed: (nextSlug: string) => void;
  visibilityPending: boolean;
  onConfirmPublishNotebook: () => void;
  trashNotebookPending: boolean;
  onConfirmTrashNotebook: () => void;
  trashPagePending: boolean;
  onConfirmTrashPage: (pageId: string) => void;
  onTrashRestored: () => void;
}

export interface WorkspaceDialogsProps {
  dialog: WorkspaceDialogState;
  onClose: () => void;
  notebook: NotebookRead;
  accessCode: string | null;
  codeEpoch: number;
  isAuthenticated: boolean;
  tree: PageTreeNode[];
  actions: WorkspaceDialogActions;
}

export function WorkspaceDialogs({
  dialog,
  onClose,
  notebook,
  accessCode,
  codeEpoch,
  isAuthenticated,
  tree,
  actions,
}: WorkspaceDialogsProps) {
  const t = useTranslator();

  if (!dialog) {
    return null;
  }

  switch (dialog.kind) {
    case 'pending-nav':
      return (
        <ConfirmModal
          title={t('editor.unsavedTitle')}
          body={t('editor.unsavedBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.discard')}
          confirmTone="danger"
          onCancel={onClose}
          onConfirm={() => actions.onConfirmPendingNav(dialog.href, dialog.state)}
        />
      );

    case 'search':
      return (
        <SearchModal
          currentNotebook={{ id: notebook.id, title: notebook.title }}
          accessCode={accessCode}
          codeEpoch={codeEpoch}
          canSearchAll={isAuthenticated}
          onSelectHit={actions.onSelectSearchHit}
          onClose={onClose}
        />
      );

    case 'slug':
      return (
        <PageSlugDialog
          key={dialog.node.id}
          pageId={dialog.node.id}
          title={dialog.node.title}
          initialSlug={dialog.node.slug}
          pending={actions.slugPending}
          error={actions.slugError}
          onSubmit={actions.onSubmitSlug}
          onClose={onClose}
        />
      );

    case 'move': {
      const moveNode = findNodeById(tree, dialog.pageId);
      if (!moveNode) {
        return null;
      }
      return (
        <PageMoveDialog
          key={moveNode.id}
          page={moveNode}
          tree={tree}
          pending={actions.movePending}
          onMove={actions.onMovePage}
          onClose={onClose}
        />
      );
    }

    case 'notebook-edit':
      return (
        <NotebookFormModal
          key={`edit-${notebook.id}`}
          mode="edit"
          initialTitle={notebook.title}
          initialDescription={notebook.description ?? ''}
          initialIcon={notebook.icon ?? ''}
          pending={actions.updateNotebookPending}
          error={actions.updateNotebookError}
          onSubmit={actions.onSubmitNotebookEdit}
          onReload={actions.onReloadNotebookEdit}
          onClose={onClose}
        />
      );

    case 'notebook-panel':
      return (
        <NotebookPanel
          key={`${notebook.id}-${dialog.mode}`}
          notebook={notebook}
          mode={dialog.mode}
          onClose={onClose}
          onChanged={actions.onNotebookChanged}
          onRenamed={actions.onNotebookRenamed}
        />
      );

    case 'confirm-publish':
      return (
        <ConfirmModal
          title={t('notebooks.publishTitle')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmPublish')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.publishAction')}
          pending={actions.visibilityPending}
          onCancel={onClose}
          onConfirm={actions.onConfirmPublishNotebook}
        />
      );

    case 'confirm-trash-notebook':
      return (
        <ConfirmModal
          title={t('notebooks.trash')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmTrash')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={actions.trashNotebookPending}
          onCancel={onClose}
          onConfirm={actions.onConfirmTrashNotebook}
        />
      );

    case 'confirm-trash-page':
      return (
        <ConfirmModal
          title={t('pages.trash')}
          subtitle={dialog.target.title}
          body={
            <p className="text-sm text-ink">
              {dialog.target.descendantCount === 1
                ? t('pages.confirmTrashBranchOne')
                : t('pages.confirmTrashBranch', { count: dialog.target.descendantCount })}
            </p>
          }
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={actions.trashPagePending}
          onCancel={onClose}
          onConfirm={() => actions.onConfirmTrashPage(dialog.target.id)}
        />
      );

    case 'trash-list':
      return (
        <PageTrashModal
          notebookId={notebook.id}
          notebookTitle={notebook.title}
          onClose={onClose}
          onRestored={actions.onTrashRestored}
        />
      );
  }
}
