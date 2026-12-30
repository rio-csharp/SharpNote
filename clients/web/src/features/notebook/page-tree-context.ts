import { createContext, useContext } from 'react';
import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';

export interface PageTreeActionsContextValue {
  userName: string;
  notebookSlug: string;
  canWrite: boolean;
  busy: boolean;
  movePending: boolean;
  inlineCreateParentId: string | null | undefined;
  inlineRenameId: string | null;
  onToggleExpand: (id: string) => void;
  onSelectPage: () => void;
  onStartCreateChild: (node: PageTreeNode) => void;
  onCommitInlineCreate: (parentId: string | null, title: string, onError: () => void) => void;
  onCancelInlineCreate: () => void;
  onStartRename: (id: string) => void;
  onCommitRename: (id: string, title: string, onError: () => void) => void;
  onCancelRename: () => void;
  onCommitIcon: (id: string, icon: string | null) => void;
  onOpenMove: (node: PageTreeNode) => void;
  onChangeSlug: (node: PageTreeNode) => void;
  onCopyLink: (node: PageTreeNode) => void;
  onTrash: (node: PageTreeNode) => void;
  onMove: (pageId: string, payload: MovePageRequest) => void;
}

export const PageTreeActionsContext = createContext<PageTreeActionsContextValue | null>(null);

export function usePageTreeActions(): PageTreeActionsContextValue {
  const value = useContext(PageTreeActionsContext);
  if (!value) {
    throw new Error('usePageTreeActions must be used within PageTreeActionsContext.Provider');
  }
  return value;
}
