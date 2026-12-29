import { useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { EMOJI_CATEGORIES, type EmojiCategory } from './emoji-catalog';
import { loadFrequentEmojis, recordFrequentEmoji } from './frequent-emojis';

export interface EmojiPickerProps {
  selected?: string;
  compact?: boolean;
  embedded?: boolean;
  onSelect: (emoji: string) => void;
  onClear?: () => void;
}

export function EmojiPicker({
  selected,
  compact = false,
  embedded = false,
  onSelect,
  onClear,
}: EmojiPickerProps) {
  const t = useTranslator();
  const gridRef = useRef<HTMLDivElement>(null);
  const [categoryId, setCategoryId] = useState<EmojiCategory['id']>('notes');
  const [frequentEmojis, setFrequentEmojis] = useState<string[]>(() => loadFrequentEmojis());
  const activeCategory =
    EMOJI_CATEGORIES.find((category) => category.id === categoryId) ?? EMOJI_CATEGORIES[0]!;

  function handleSelectCategory(nextId: EmojiCategory['id']): void {
    setCategoryId(nextId);
    if (gridRef.current) {
      gridRef.current.scrollTop = 0;
    }
  }

  function handleSelect(emoji: string): void {
    setFrequentEmojis(recordFrequentEmoji(emoji));
    onSelect(emoji);
  }

  return (
    <div
      role="group"
      aria-label={t('emoji.pickerLabel')}
      className={
        embedded
          ? 'flex flex-col gap-2'
          : `flex flex-col gap-2 rounded-2xl border border-line-strong/35 bg-elevated shadow-sm backdrop-blur-md ${
              compact ? 'p-2' : 'p-3'
            }`
      }
    >
      <div className="flex flex-col gap-1 border-b border-ink/8 pb-2">
        <div className="flex items-center justify-between gap-2 px-0.5">
          <span className="text-[0.6875rem] font-medium text-muted">{t('emoji.frequent')}</span>
          {onClear && selected?.trim() && (
            <button
              type="button"
              onClick={onClear}
              className="btn btn--text h-5 shrink-0 px-1.5 text-xs text-muted hover:text-error"
            >
              {t('notebooks.iconClear')}
            </button>
          )}
        </div>
        <div className={`grid gap-0.5 ${compact ? 'grid-cols-6' : 'grid-cols-9'}`}>
          {frequentEmojis.slice(0, compact ? 6 : 9).map((emoji) => {
            const isSelected = selected?.trim() === emoji;
            return (
              <button
                key={`frequent-${emoji}`}
                type="button"
                aria-label={emoji}
                onClick={() => handleSelect(emoji)}
                className={`flex cursor-pointer items-center justify-center rounded-lg transition-colors ${
                  compact ? 'h-7 text-base' : 'h-8.5 text-lg'
                } ${
                  isSelected
                    ? 'bg-primary/18 ring-1 ring-primary/50'
                    : 'hover:bg-ink/8 focus-visible:bg-ink/10'
                }`}
              >
                <span aria-hidden="true">{emoji}</span>
              </button>
            );
          })}
        </div>
      </div>

      <div className="flex flex-col gap-1">
        <span className="px-0.5 text-[0.6875rem] font-medium text-muted">
          {t(activeCategory.labelKey)}
        </span>
        <div
          ref={gridRef}
          className={`grid gap-0.5 overflow-y-auto pr-0.5 ${
            compact ? 'max-h-36 grid-cols-6' : 'max-h-56 grid-cols-9'
          }`}
        >
          {activeCategory.emojis.map((emoji) => {
            const isSelected = selected?.trim() === emoji;
            return (
              <button
                key={emoji}
                type="button"
                aria-label={emoji}
                onClick={() => handleSelect(emoji)}
                className={`flex cursor-pointer items-center justify-center rounded-lg transition-colors ${
                  compact ? 'h-7 text-base' : 'h-8.5 text-lg'
                } ${
                  isSelected
                    ? 'bg-primary/18 ring-1 ring-primary/50'
                    : 'hover:bg-ink/8 focus-visible:bg-ink/10'
                }`}
              >
                <span aria-hidden="true">{emoji}</span>
              </button>
            );
          })}
        </div>
      </div>

      <div className="flex items-center justify-between gap-0.5 border-t border-ink/8 pt-2">
        {EMOJI_CATEGORIES.map((category) => {
          const active = category.id === activeCategory.id;
          const label = t(category.labelKey);
          return (
            <button
              key={category.id}
              type="button"
              aria-label={label}
              title={label}
              aria-pressed={active}
              onClick={() => handleSelectCategory(category.id)}
              className={`flex flex-1 cursor-pointer items-center justify-center rounded-lg transition-colors ${
                compact ? 'h-7 text-sm' : 'h-8 text-base'
              } ${active ? 'bg-primary/14 ring-1 ring-primary/35' : 'hover:bg-ink/8'}`}
            >
              <span aria-hidden="true">{category.icon}</span>
            </button>
          );
        })}
      </div>
    </div>
  );
}
