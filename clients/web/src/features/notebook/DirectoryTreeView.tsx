import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import type { DirectoryTreeNode } from './directory-tree-parser';
import { SegmentedSwitch } from './SegmentedSwitch';
import type { DirectoryTreeController } from './use-directory-tree-controller';

const CODE_EXTENSIONS = new Set([
  'ts',
  'tsx',
  'js',
  'jsx',
  'mjs',
  'cjs',
  'cs',
  'fs',
  'py',
  'go',
  'rs',
  'java',
  'kt',
  'kts',
  'c',
  'cc',
  'cpp',
  'h',
  'hpp',
  'html',
  'htm',
  'css',
  'scss',
  'sass',
  'less',
  'vue',
  'svelte',
  'svg',
  'xml',
  'sql',
  'sh',
  'bash',
  'zsh',
  'ps1',
  'rb',
  'php',
  'swift',
  'dart',
  'lua',
  'r',
]);

const DATA_EXTENSIONS = new Set(['json', 'jsonc', 'yaml', 'yml', 'toml', 'ini', 'env', 'lock']);
const IMAGE_EXTENSIONS = new Set(['png', 'jpg', 'jpeg', 'gif', 'webp', 'ico', 'avif', 'bmp']);

type FileIconKind = 'folder' | 'code' | 'data' | 'image' | 'file';

function getIconKind(node: DirectoryTreeNode): FileIconKind {
  if (node.isDirectory) {
    return 'folder';
  }
  const lower = node.name.toLowerCase();
  if (lower === '.env' || lower.startsWith('.env.')) {
    return 'data';
  }
  const dotIndex = lower.lastIndexOf('.');
  if (dotIndex <= 0) {
    return 'file';
  }
  const ext = lower.slice(dotIndex + 1);
  if (CODE_EXTENSIONS.has(ext)) return 'code';
  if (DATA_EXTENSIONS.has(ext)) return 'data';
  if (IMAGE_EXTENSIONS.has(ext)) return 'image';
  return 'file';
}

function NodeIcon({ kind }: { kind: FileIconKind }) {
  switch (kind) {
    case 'folder':
      return (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5 shrink-0 text-muted"
        >
          <path d="M2 4.25A1.25 1.25 0 0 1 3.25 3h2.9c.33 0 .65.13.88.37l.94.94c.23.23.55.37.88.37h3.9A1.25 1.25 0 0 1 14 5.93v5.82A1.25 1.25 0 0 1 12.75 13h-9.5A1.25 1.25 0 0 1 2 11.75v-7.5Z" />
        </svg>
      );
    case 'code':
      return (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5 shrink-0 text-muted"
        >
          <path d="M5.25 4.75 2 8l3.25 3.25" />
          <path d="M10.75 4.75 14 8l-3.25 3.25" />
          <path d="M9.25 3.25 6.75 12.75" />
        </svg>
      );
    case 'data':
      return (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5 shrink-0 text-muted"
        >
          <rect x="2.75" y="2.25" width="10.5" height="11.5" rx="1.5" />
          <path d="M5.5 5.75h5" />
          <path d="M5.5 8h5" />
          <path d="M5.5 10.25h3.25" />
        </svg>
      );
    case 'image':
      return (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5 shrink-0 text-muted"
        >
          <rect x="2.25" y="2.75" width="11.5" height="10.5" rx="1.5" />
          <circle cx="5.75" cy="6" r="1" />
          <path d="m3.5 11.75 3.25-3.25 2.25 2.25 1.75-1.75 2 2.75" />
        </svg>
      );
    default:
      return (
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5 shrink-0 text-muted"
        >
          <path d="M4 2.25h5.25L12.5 5.5v8.25a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V3.25a1 1 0 0 1 1-1Z" />
          <path d="M9 2.25V5.5h3.5" />
          <path d="M5.5 8.5h5" />
          <path d="M5.5 11h3.5" />
        </svg>
      );
  }
}

function renderHighlightedText(text: string, query: string) {
  const trimmed = query.trim();
  if (!trimmed) {
    return text;
  }
  const lower = text.toLowerCase();
  const lowerQuery = trimmed.toLowerCase();
  const parts: (string | { match: string; key: number })[] = [];
  let cursor = 0;

  while (cursor < text.length) {
    const index = lower.indexOf(lowerQuery, cursor);
    if (index === -1) {
      parts.push(text.slice(cursor));
      break;
    }
    if (index > cursor) {
      parts.push(text.slice(cursor, index));
    }
    parts.push({ match: text.slice(index, index + trimmed.length), key: index });
    cursor = index + trimmed.length;
  }

  if (parts.length === 1 && typeof parts[0] === 'string') {
    return text;
  }

  return parts.map((part) =>
    typeof part === 'string' ? (
      part
    ) : (
      <mark key={part.key} className="rounded-xs bg-primary/20 px-0.5 text-inherit">
        {part.match}
      </mark>
    ),
  );
}

function filterTreeNodes(nodes: DirectoryTreeNode[], query: string): DirectoryTreeNode[] {
  const normalized = query.trim().toLowerCase();
  if (!normalized) {
    return nodes;
  }

  const result: DirectoryTreeNode[] = [];
  for (const node of nodes) {
    const selfMatches =
      node.displayName.toLowerCase().includes(normalized) ||
      node.path.toLowerCase().includes(normalized) ||
      (node.comment?.toLowerCase().includes(normalized) ?? false);

    if (selfMatches) {
      result.push(node);
      continue;
    }

    if (node.children.length > 0) {
      const filteredChildren = filterTreeNodes(node.children, query);
      if (filteredChildren.length > 0) {
        result.push({ ...node, children: filteredChildren });
      }
    }
  }
  return result;
}

export function DirectoryTreeActionButtons({
  controller,
  compact = false,
}: {
  controller: DirectoryTreeController;
  compact?: boolean;
}) {
  const t = useTranslator();
  if (!controller.parsed || controller.showSource) {
    return null;
  }

  const iconButtonClass = compact
    ? 'cursor-pointer rounded p-1 text-muted transition-colors hover:bg-ink/8 hover:text-ink'
    : 'cursor-pointer rounded-md p-1 text-muted transition-colors hover:bg-ink/6 hover:text-ink';

  return (
    <>
      <button
        type="button"
        aria-label={t('editor.treeSearch')}
        aria-pressed={controller.searchOpen}
        title={t('editor.treeSearch')}
        onClick={controller.toggleSearch}
        className={`${iconButtonClass} ${controller.searchOpen ? 'bg-ink/8 text-ink' : ''}`}
      >
        <svg
          viewBox="0 0 16 16"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.5"
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
          className="h-3.5 w-3.5"
        >
          <circle cx="7" cy="7" r="4.5" />
          <path d="m10.5 10.5 3 3" />
        </svg>
      </button>

      {controller.parsed.folderIds.length > 0 && (
        <button
          type="button"
          aria-label={
            controller.allCollapsed ? t('editor.treeExpandAll') : t('editor.treeCollapseAll')
          }
          title={
            controller.allCollapsed ? t('editor.treeExpandAll') : t('editor.treeCollapseAll')
          }
          onClick={controller.toggleCollapseAll}
          className={iconButtonClass}
        >
          {controller.allCollapsed ? (
            <svg
              viewBox="0 0 16 16"
              fill="none"
              stroke="currentColor"
              strokeWidth="1.5"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
              className="h-3.5 w-3.5"
            >
              <path d="m4.5 6 3.5-3.5L11.5 6" />
              <path d="m4.5 10 3.5 3.5L11.5 10" />
            </svg>
          ) : (
            <svg
              viewBox="0 0 16 16"
              fill="none"
              stroke="currentColor"
              strokeWidth="1.5"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
              className="h-3.5 w-3.5"
            >
              <path d="m4.5 3.5 3.5 3.5 3.5-3.5" />
              <path d="m4.5 12.5 3.5-3.5 3.5 3.5" />
            </svg>
          )}
        </button>
      )}
    </>
  );
}

export function DirectoryTreeModeSwitch({
  controller,
  compact = false,
}: {
  controller: DirectoryTreeController;
  compact?: boolean;
}) {
  const t = useTranslator();
  if (!controller.parsed) {
    return null;
  }

  return (
    <SegmentedSwitch
      label={t('editor.treeTitle')}
      leftLabel={t('editor.treeViewTree')}
      rightLabel={t('editor.treeViewCode')}
      isRightActive={controller.showSource}
      onSelectLeft={() => controller.setShowSource(false)}
      onSelectRight={() => controller.setShowSource(true)}
      compact={compact}
    />
  );
}

export function DirectoryTreeHeaderControls({
  controller,
  compact = false,
}: {
  controller: DirectoryTreeController;
  compact?: boolean;
}) {
  return (
    <>
      <DirectoryTreeActionButtons controller={controller} compact={compact} />
      <DirectoryTreeModeSwitch controller={controller} compact={compact} />
    </>
  );
}

interface TreeRowProps {
  node: DirectoryTreeNode;
  depth: number;
  compact: boolean;
  isFiltering: boolean;
  searchQuery: string;
  collapsedIds: ReadonlySet<string>;
  copiedId: string | null;
  onToggleFolder: (id: string) => void;
  onCopyPath: (node: DirectoryTreeNode) => void;
}

function DirectoryTreeRow({
  node,
  depth,
  compact,
  isFiltering,
  searchQuery,
  collapsedIds,
  copiedId,
  onToggleFolder,
  onCopyPath,
}: TreeRowProps) {
  const t = useTranslator();
  const hasChildren = node.children.length > 0;
  const isExpanded = hasChildren && (isFiltering || !collapsedIds.has(node.id));
  const indentPx = depth * (compact ? 14 : 18) + (compact ? 6 : 10);
  const isCopied = copiedId === node.id;

  return (
    <li>
      <div
        style={{ paddingLeft: `${indentPx}px` }}
        className={`group flex items-center justify-between gap-2 rounded-lg pr-2 transition-colors hover:bg-ink/6 ${
          compact ? 'py-1 text-[11px]' : 'py-1.5 text-[13px]'
        }`}
      >
        {hasChildren ? (
          <button
            type="button"
            aria-expanded={isExpanded}
            onClick={() => onToggleFolder(node.id)}
            className="flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 rounded text-left focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-primary"
          >
            <span className="flex h-4 w-4 shrink-0 items-center justify-center text-muted transition-colors group-hover:text-ink">
              <svg
                viewBox="0 0 16 16"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.6"
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
                className={`h-3 w-3 transition-transform duration-150 ${isExpanded ? 'rotate-90' : ''}`}
              >
                <path d="m6 4 4 4-4 4" />
              </svg>
            </span>

            <NodeIcon kind={getIconKind(node)} />

            <span className="truncate font-mono text-ink">
              {renderHighlightedText(node.displayName, searchQuery)}
            </span>

            {node.comment && (
              <span
                className={`truncate text-muted/75 ${compact ? 'text-[10px]' : 'text-xs'}`}
                title={node.comment}
              >
                {renderHighlightedText(node.comment, searchQuery)}
              </span>
            )}
          </button>
        ) : (
          <div className="flex min-w-0 flex-1 items-center gap-1.5">
            <span className="h-4 w-4 shrink-0" aria-hidden="true" />
            <NodeIcon kind={getIconKind(node)} />
            <span className="truncate font-mono text-ink">
              {renderHighlightedText(node.displayName, searchQuery)}
            </span>
            {node.comment && (
              <span
                className={`truncate text-muted/75 ${compact ? 'text-[10px]' : 'text-xs'}`}
                title={node.comment}
              >
                {renderHighlightedText(node.comment, searchQuery)}
              </span>
            )}
          </div>
        )}

        <button
          type="button"
          onClick={() => onCopyPath(node)}
          className={`flex shrink-0 cursor-pointer items-center gap-1 rounded px-1.5 py-0.5 text-muted transition-opacity hover:bg-ink/8 hover:text-ink focus-visible:opacity-100 [@media(hover:none)]:opacity-100 ${
            compact ? 'text-[10px]' : 'text-[11px]'
          } ${isCopied ? 'opacity-100 text-primary' : 'opacity-0 group-hover:opacity-100'}`}
        >
          <svg
            viewBox="0 0 16 16"
            fill="none"
            stroke="currentColor"
            strokeWidth="1.4"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
            className="h-3 w-3"
          >
            <rect x="5.25" y="5.25" width="8" height="8" rx="1.25" />
            <path d="M10.75 5.25V3.5A1.25 1.25 0 0 0 9.5 2.25h-6A1.25 1.25 0 0 0 2.25 3.5v6A1.25 1.25 0 0 0 3.5 10.75h1.75" />
          </svg>
          <span>{isCopied ? t('notebooks.copied') : t('editor.treeCopyPath')}</span>
        </button>
      </div>

      {hasChildren && isExpanded && (
        <ul className="m-0 list-none p-0">
          {node.children.map((child) => (
            <DirectoryTreeRow
              key={child.id}
              node={child}
              depth={depth + 1}
              compact={compact}
              isFiltering={isFiltering}
              searchQuery={searchQuery}
              collapsedIds={collapsedIds}
              copiedId={copiedId}
              onToggleFolder={onToggleFolder}
              onCopyPath={onCopyPath}
            />
          ))}
        </ul>
      )}
    </li>
  );
}

export function DirectoryTreeView({
  controller,
  compact = false,
}: {
  controller: DirectoryTreeController;
  compact?: boolean;
}) {
  const t = useTranslator();
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const copyTimerRef = useRef<number | null>(null);
  const searchInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (controller.searchOpen) {
      searchInputRef.current?.focus();
    }
  }, [controller.searchOpen]);

  useEffect(() => {
    return () => {
      if (copyTimerRef.current !== null) {
        window.clearTimeout(copyTimerRef.current);
      }
    };
  }, []);

  const visibleRoots = useMemo(() => {
    if (!controller.parsed) {
      return [];
    }
    return filterTreeNodes(controller.parsed.roots, controller.searchQuery);
  }, [controller.parsed, controller.searchQuery]);

  if (!controller.parsed) {
    return null;
  }

  async function handleCopyPath(node: DirectoryTreeNode): Promise<void> {
    try {
      await navigator.clipboard.writeText(node.path);
      setCopiedId(node.id);
      if (copyTimerRef.current !== null) {
        window.clearTimeout(copyTimerRef.current);
      }
      copyTimerRef.current = window.setTimeout(() => {
        setCopiedId(null);
        copyTimerRef.current = null;
      }, 1800);
    } catch {
      // Ignore clipboard permission errors in restricted contexts.
    }
  }

  const isFiltering = controller.searchQuery.trim().length > 0;

  return (
    <div className="select-none">
      {controller.searchOpen && (
        <div className="border-b border-ink/8 px-2.5 py-1.5">
          <div className="flex items-center gap-1.5 rounded-lg border border-ink/12 bg-surface-soft/70 px-2 py-1 focus-within:border-primary">
            <input
              ref={searchInputRef}
              type="text"
              value={controller.searchQuery}
              onChange={(e) => controller.setSearchQuery(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Escape') {
                  e.stopPropagation();
                  controller.closeSearch();
                }
              }}
              placeholder={t('editor.treeSearchPlaceholder')}
              aria-label={t('editor.treeSearch')}
              className={`w-full bg-transparent text-ink outline-none placeholder:text-muted/60 ${
                compact ? 'text-[11px]' : 'text-xs'
              }`}
            />
            {controller.searchQuery && (
              <button
                type="button"
                aria-label={t('home.searchClear')}
                onClick={() => controller.setSearchQuery('')}
                className="cursor-pointer rounded px-1 text-xs text-muted hover:text-ink"
              >
                ×
              </button>
            )}
          </div>
        </div>
      )}

      <div className={`overflow-y-auto px-1.5 py-1.5 ${compact ? 'max-h-72' : 'max-h-[26rem]'}`}>
        {visibleRoots.length === 0 ? (
          <p className={`px-3 py-4 text-center text-muted ${compact ? 'text-[11px]' : 'text-xs'}`}>
            {t('editor.treeSearchEmpty')}
          </p>
        ) : (
          <ul aria-label={t('editor.treeTitle')} className="m-0 list-none p-0">
            {visibleRoots.map((root) => (
              <DirectoryTreeRow
                key={root.id}
                node={root}
                depth={0}
                compact={compact}
                isFiltering={isFiltering}
                searchQuery={controller.searchQuery}
                collapsedIds={controller.collapsedIds}
                copiedId={copiedId}
                onToggleFolder={controller.toggleFolder}
                onCopyPath={(node) => void handleCopyPath(node)}
              />
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
