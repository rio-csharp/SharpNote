import { useMemo, useState } from 'react';
import { parseDirectoryTree, type ParsedDirectoryTree } from './directory-tree-parser';

export interface DirectoryTreeController {
  parsed: ParsedDirectoryTree | null;
  showSource: boolean;
  setShowSource: (value: boolean) => void;
  searchOpen: boolean;
  toggleSearch: () => void;
  closeSearch: () => void;
  searchQuery: string;
  setSearchQuery: (value: string) => void;
  collapsedIds: ReadonlySet<string>;
  allCollapsed: boolean;
  toggleFolder: (id: string) => void;
  toggleCollapseAll: () => void;
}

export function useDirectoryTreeController(code: string, enabled: boolean): DirectoryTreeController {
  const parsed = useMemo(() => (enabled ? parseDirectoryTree(code) : null), [code, enabled]);
  const [showSource, setShowSource] = useState(false);
  const [searchOpen, setSearchOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [collapsedIds, setCollapsedIds] = useState<Set<string>>(() => new Set());

  const validFolderIds = useMemo(() => new Set(parsed?.folderIds ?? []), [parsed]);
  const activeCollapsedIds = useMemo(() => {
    const next = new Set<string>();
    for (const id of collapsedIds) {
      if (validFolderIds.has(id)) {
        next.add(id);
      }
    }
    return next;
  }, [collapsedIds, validFolderIds]);

  const allCollapsed = Boolean(
    parsed && parsed.folderIds.length > 0 && activeCollapsedIds.size >= parsed.folderIds.length,
  );

  function toggleFolder(id: string): void {
    setCollapsedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  function toggleCollapseAll(): void {
    if (!parsed || parsed.folderIds.length === 0) {
      return;
    }
    setCollapsedIds(allCollapsed ? new Set() : new Set(parsed.folderIds));
  }

  function toggleSearch(): void {
    setSearchOpen((prev) => {
      if (prev) {
        setSearchQuery('');
      }
      return !prev;
    });
  }

  function closeSearch(): void {
    setSearchOpen(false);
    setSearchQuery('');
  }

  return {
    parsed,
    showSource,
    setShowSource,
    searchOpen,
    toggleSearch,
    closeSearch,
    searchQuery,
    setSearchQuery,
    collapsedIds: activeCollapsedIds,
    allCollapsed,
    toggleFolder,
    toggleCollapseAll,
  };
}
