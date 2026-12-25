import { useCallback, useState, type MouseEvent as ReactMouseEvent, type RefObject } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { useAudioPlayerStore } from '@core/media/audio-player-store';
import type { FootnotePopoverTarget } from './FootnotePopover';
import type { WordPopoverTarget } from './WordPronunciationPopover';

function computePopoverPosition(container: HTMLElement, anchor: Element): { top: number; left: number } {
  const containerRect = container.getBoundingClientRect();
  const anchorRect = anchor.getBoundingClientRect();
  const popoverWidth = Math.min(320, Math.max(240, containerRect.width - 16));
  const left = Math.max(
    0,
    Math.min(anchorRect.left - containerRect.left, Math.max(0, containerRect.width - popoverWidth)),
  );
  return {
    top: anchorRect.bottom - containerRect.top + 6,
    left,
  };
}

interface UseReadModeInteractionsOptions {
  isEditing: boolean;
  accessCode: string | null;
  containerRef: RefObject<HTMLDivElement | null>;
}

export function useReadModeInteractions({
  isEditing,
  accessCode,
  containerRef,
}: UseReadModeInteractionsOptions) {
  const t = useTranslator();
  const [wordPopover, setWordPopover] = useState<WordPopoverTarget | null>(null);
  const [footnotePopover, setFootnotePopover] = useState<FootnotePopoverTarget | null>(null);

  const handleReadClick = useCallback(
    (event: ReactMouseEvent<HTMLDivElement>): void => {
      if (isEditing || !(event.target instanceof Element)) return;

      const audioMark = event.target.closest('span[data-audio-href]');
      if (audioMark) {
        const href = audioMark.getAttribute('data-audio-href')?.trim();
        if (href) {
          useAudioPlayerStore.getState().toggleInline(`audio-mark:${href}`, href, accessCode);
          return;
        }
      }

      const pronunciation = event.target.closest('span[data-pronunciation]');
      if (pronunciation) {
        const word = pronunciation.textContent?.trim();
        if (word) {
          const lower = word.toLowerCase();
          useAudioPlayerStore
            .getState()
            .toggleInline(`pronunciation:${lower}`, `/api/pronunciations/${encodeURIComponent(lower)}/audio`);

          const container = containerRef.current;
          if (container) {
            const { top, left } = computePopoverPosition(container, pronunciation);
            setFootnotePopover(null);
            setWordPopover({ word, top, left });
          }
          return;
        }
      }

      const fnRef = event.target.closest('sup[data-footnote-ref]');
      if (!fnRef) return;
      const id = fnRef.getAttribute('data-footnote-ref');
      if (!id) return;
      const container = containerRef.current;
      const target = container?.querySelector(`[data-footnote-id="${CSS.escape(id)}"]`);
      if (container && target) {
        const text = (target.querySelector('.sn-footnote__body')?.textContent ?? target.textContent ?? '').trim();
        const { top, left } = computePopoverPosition(container, fnRef);
        setWordPopover(null);
        setFootnotePopover({
          id,
          text: text || t('editor.footnoteEmpty'),
          top,
          left,
        });
      }
    },
    [accessCode, containerRef, isEditing, t],
  );

  return {
    wordPopover,
    setWordPopover,
    footnotePopover,
    setFootnotePopover,
    handleReadClick,
  };
}
