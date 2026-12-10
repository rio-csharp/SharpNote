import { useId, useRef, useState } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { PageDetail, PageTreeNode } from '@core/pages/page-api';
import type { OutlineItem } from './editor/block-adapter';

export type RightPanelTab = 'outline' | 'ai';

const TAB_IDS: readonly RightPanelTab[] = ['outline', 'ai'];

export interface RightPanelProps {
  userName: string;
  notebookSlug: string;
  activePage: PageDetail | null;
  activeTreeNode: PageTreeNode | null;
  outline?: readonly OutlineItem[];
  onSelectOutline?: (item: OutlineItem) => void;
  onClose?: () => void;
}

export function RightPanel({
  userName,
  notebookSlug,
  activePage,
  activeTreeNode,
  outline = [],
  onSelectOutline,
  onClose,
}: RightPanelProps) {
  const t = useTranslator();
  const instanceId = useId();
  const [tab, setTab] = useState<RightPanelTab>('outline');
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;
  const folderChildren = activePage?.kind === 'folder' ? (activeTreeNode?.children ?? []) : [];

  const activeIndex = TAB_IDS.indexOf(tab);
  const tabId = (id: RightPanelTab) => `${instanceId}-tab-${id}`;
  const panelId = (id: RightPanelTab) => `${instanceId}-panel-${id}`;

  function activateAt(index: number): void {
    const next = TAB_IDS[index];
    if (!next) {
      return;
    }
    setTab(next);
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
                onClick={() => setTab(id)}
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
        id={panelId(tab)}
        role="tabpanel"
        aria-labelledby={tabId(tab)}
        tabIndex={0}
        className="flex min-h-0 flex-1 flex-col overflow-y-auto p-4 outline-none"
      >
        {tab === 'outline' ? (
          activePage === null ? (
            <p className="text-xs leading-relaxed text-muted">{t('pages.outlineOverviewHint')}</p>
          ) : folderChildren.length > 0 ? (
            <ul className="flex flex-col gap-1">
              {folderChildren.map((child) => (
                <li key={child.id}>
                  <Link
                    to={`${baseUrl}/${encodeURIComponent(child.slug)}`}
                    onClick={onClose}
                    className="block truncate rounded-lg px-2 py-1.5 text-xs text-muted transition-colors hover:bg-ink/5 hover:text-ink"
                  >
                    {child.title}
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
          )
        ) : (
          <div className="flex flex-col items-center gap-2.5 rounded-2xl border border-dashed border-line-strong/45 bg-card/55 px-4 py-8 text-center">
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-primary/14 text-primary">
              <svg
                className="h-4.5 w-4.5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="M12 3 9.8 8.8 4 11l5.8 2.2L12 19l2.2-5.8L20 11l-5.8-2.2L12 3Z" />
              </svg>
            </span>
            <p className="text-sm font-medium text-ink">{t('pages.aiPlaceholderTitle')}</p>
            <p className="text-xs leading-relaxed text-muted">{t('pages.aiPlaceholderBody')}</p>
          </div>
        )}
      </div>
    </div>
  );
}
