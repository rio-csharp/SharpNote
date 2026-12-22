import { lazy, Suspense, useId, useRef, useState } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { PageDetail, PageTreeNode } from '@core/pages/page-api';
import type { OutlineItem } from './editor/block-adapter';

const AiChatPanel = lazy(() =>
  import('./AiChatPanel').then((module) => ({ default: module.AiChatPanel })),
);

export type RightPanelTab = 'outline' | 'ai';

const TAB_IDS: readonly RightPanelTab[] = ['outline', 'ai'];

export interface RightPanelProps {
  notebookId: string;
  userName: string;
  notebookSlug: string;
  activePage: PageDetail | null;
  activeTreeNode: PageTreeNode | null;
  outline?: readonly OutlineItem[];
  onSelectOutline?: (item: OutlineItem) => void;
  onWorkspaceMutated?: () => void;
  onClose?: () => void;
}

export function RightPanel({
  notebookId,
  userName,
  notebookSlug,
  activePage,
  activeTreeNode,
  outline = [],
  onSelectOutline,
  onWorkspaceMutated,
  onClose,
}: RightPanelProps) {
  const t = useTranslator();
  const instanceId = useId();
  const [tab, setTab] = useState<RightPanelTab>('outline');
  const [aiMounted, setAiMounted] = useState(false);
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);

  function selectTab(next: RightPanelTab): void {
    setTab(next);
    if (next === 'ai') {
      setAiMounted(true);
    }
  }

  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;
  const childLinks = outline.length === 0 ? (activeTreeNode?.children ?? []) : [];

  const activeIndex = TAB_IDS.indexOf(tab);
  const tabId = (id: RightPanelTab) => `${instanceId}-tab-${id}`;
  const panelId = (id: RightPanelTab) => `${instanceId}-panel-${id}`;

  function activateAt(index: number): void {
    const next = TAB_IDS[index];
    if (!next) {
      return;
    }
    selectTab(next);
    tabRefs.current[index]?.focus();
  }

  return (
    <div className="flex h-full flex-col">
      <div
        className="flex h-12 shrink-0 items-center justify-between gap-1 border-b border-ink/8 px-3"
        role="tablist"
        aria-label={t('pages.toggleRightPanel')}
      >
        <div className="flex items-center gap-1">
          {TAB_IDS.map((id, index) => {
            const selected = tab === id;
            const label = id === 'outline' ? t('pages.panelOutline') : t('pages.panelAi');
            return (
              <button
                key={id}
                ref={(element) => {
                  tabRefs.current[index] = element;
                }}
                id={tabId(id)}
                type="button"
                role="tab"
                aria-selected={selected}
                aria-controls={panelId(id)}
                tabIndex={selected ? 0 : -1}
                onClick={() => selectTab(id)}
                onKeyDown={(event) => {
                  let nextIndex: number | null = null;
                  if (event.key === 'ArrowRight') {
                    nextIndex = (activeIndex + 1) % TAB_IDS.length;
                  } else if (event.key === 'ArrowLeft') {
                    nextIndex = (activeIndex - 1 + TAB_IDS.length) % TAB_IDS.length;
                  } else if (event.key === 'Home') {
                    nextIndex = 0;
                  } else if (event.key === 'End') {
                    nextIndex = TAB_IDS.length - 1;
                  }
                  if (nextIndex !== null) {
                    event.preventDefault();
                    activateAt(nextIndex);
                  }
                }}
                className={`relative cursor-pointer rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary ${
                  selected
                    ? 'bg-primary/12 text-primary'
                    : 'text-muted hover:bg-ink/5 hover:text-ink'
                }`}
              >
                {label}
              </button>
            );
          })}
        </div>

        {onClose && (
          <button
            type="button"
            className="btn btn--icon h-8 w-8 md:hidden"
            aria-label={t('notebooks.close')}
            onClick={onClose}
          >
            <svg
              className="h-4 w-4"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={2}
              strokeLinecap="round"
              aria-hidden="true"
            >
              <path d="M18 6 6 18M6 6l12 12" />
            </svg>
          </button>
        )}
      </div>

      <div
        id={panelId('outline')}
        role="tabpanel"
        aria-labelledby={tabId('outline')}
        tabIndex={0}
        hidden={tab !== 'outline'}
        className={
          tab === 'outline'
            ? 'flex min-h-0 flex-1 flex-col overflow-y-auto p-4 outline-none'
            : 'hidden'
        }
      >
        {activePage === null ? (
          <p className="text-xs leading-relaxed text-muted">{t('pages.outlineOverviewHint')}</p>
        ) : childLinks.length > 0 ? (
          <ul className="flex flex-col gap-1">
            {childLinks.map((child) => (
              <li key={child.id}>
                <Link
                  to={`${baseUrl}/${encodeURIComponent(child.slug)}`}
                  onClick={onClose}
                  className="block truncate rounded-lg px-2 py-1.5 text-xs text-muted transition-colors hover:bg-ink/5 hover:text-ink"
                >
                  {child.icon ? `${child.icon} ${child.title}` : child.title}
                </Link>
              </li>
            ))}
          </ul>
        ) : outline.length > 0 ? (
          <ul className="flex flex-col gap-0.5">
            {outline.map((item) => (
              <li key={item.id}>
                <button
                  type="button"
                  style={{ paddingLeft: `${(item.level - 1) * 0.75 + 0.5}rem` }}
                  onClick={() => {
                    onSelectOutline?.(item);
                    onClose?.();
                  }}
                  className="block w-full cursor-pointer truncate rounded-lg py-1.5 pr-2 text-left text-xs text-muted transition-colors hover:bg-ink/5 hover:text-ink"
                >
                  {item.text}
                </button>
              </li>
            ))}
          </ul>
        ) : (
          <p className="text-xs leading-relaxed text-muted">{t('pages.outlineEmpty')}</p>
        )}
      </div>

      <div
        id={panelId('ai')}
        role="tabpanel"
        aria-labelledby={tabId('ai')}
        tabIndex={0}
        hidden={tab !== 'ai'}
        className={
          tab === 'ai'
            ? 'flex min-h-0 flex-1 flex-col overflow-y-auto p-4 outline-none'
            : 'hidden'
        }
      >
        {aiMounted && (
          <Suspense fallback={null}>
            <AiChatPanel
              key={notebookId}
              notebookId={notebookId}
              pageId={activePage?.id}
              active={tab === 'ai'}
              onWorkspaceMutated={onWorkspaceMutated}
            />
          </Suspense>
        )}
      </div>
    </div>
  );
}
