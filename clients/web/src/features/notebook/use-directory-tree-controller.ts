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
  collapsedPaths: ReadonlySet<string>;
  allCollapsed: boolean;
  toggleFolder: (path: string) => void;
  toggleCollapseAll: () => void;
}

export function useDirectoryTreeController(code: string, enabled: boolean): DirectoryTreeController {
  const parsed = useMemo(() => (enabled ? parseDirectoryTree(code) : null), [code, enabled]);
  const [showSource, setShowSource] = useState(false);
  const [searchOpen, setSearchOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [collapsedPaths, setCollapsedPaths] = useState<Set<string>>(() => new Set());

  const validFolderPaths = useMemo(() => new Set(parsed?.folderPaths ?? []), [parsed]);
  const activeCollapsedPaths = useMemo(() => {
    const next = new Set<string>();
    for (const path of collapsedPaths) {
      if (validFolderPaths.has(path)) {
        next.add(path);
      }
    }
    return next;
  }, [collapsedPaths, validFolderPaths]);

  const allCollapsed = Boolean(
    parsed && parsed.folderPaths.length > 0 && activeCollapsedPaths.size >= parsed.folderPaths.length,
  );

  function toggleFolder(path: string): void {
    setCollapsedPaths((prev) => {
      const next = new Set(prev);
      if (next.has(path)) {
        next.delete(path);
      } else {
        next.add(path);
      }
      return next;
    });
  }

  function toggleCollapseAll(): void {
    if (!parsed || parsed.folderPaths.length === 0) {
      return;
    }
    setCollapsedPaths(allCollapsed ? new Set() : new Set(parsed.folderPaths));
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
    collapsedPaths: activeCollapsedPaths,
    allCollapsed,
    toggleFolder,
    toggleCollapseAll,
  };
}
