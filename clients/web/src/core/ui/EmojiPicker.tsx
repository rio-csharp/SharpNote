import { useState } from 'react';
import { useTranslator } from '@core/i18n/translator';

interface EmojiCategory {
  id: 'notes' | 'study' | 'ideas' | 'tech' | 'nature' | 'symbols';
  labelKey:
    | 'emoji.notes'
    | 'emoji.study'
    | 'emoji.ideas'
    | 'emoji.tech'
    | 'emoji.nature'
    | 'emoji.symbols';
  icon: string;
  emojis: readonly string[];
}

const EMOJI_CATEGORIES: readonly EmojiCategory[] = [
  {
    id: 'notes',
    labelKey: 'emoji.notes',
    icon: '📘',
    emojis: [
      '📘', '📗', '📙', '📕', '📓', '📔', '📒', '📚',
      '📖', '📝', '📄', '📃', '📑', '🗂️', '📁', '📂',
      '📋', '📌', '📍', '📎', '🔖', '🏷️', '✏️', '🖊️',
    ],
  },
  {
    id: 'study',
    labelKey: 'emoji.study',
    icon: '🎓',
    emojis: [
      '🎓', '🧠', '🗣️', '💬', '🔤', '🌍', '🌐', '🎧',
      '🎙️', '🔊', '🎵', '🎼', '📐', '📏', '🔬', '🧪',
      '🧮', '📊', '📈', '📉', '🗓️', '⏰', '✅', '💯',
    ],
  },
  {
    id: 'ideas',
    labelKey: 'emoji.ideas',
    icon: '💡',
    emojis: [
      '💡', '🚀', '🎯', '🔥', '⭐', '🌟', '✨', '🏆',
      '🥇', '🎉', '🎨', '🧩', '🔮', '🧭', '🗺️', '💎',
      '⚡', '🌈', '🎬', '📸', '🎮', '♟️', '🎭', '🎪',
    ],
  },
  {
    id: 'tech',
    labelKey: 'emoji.tech',
    icon: '💻',
    emojis: [
      '💻', '🖥️', '⌨️', '🖱️', '📱', '⚙️', '🔧', '🛠️',
      '🔨', '🧰', '🤖', '🗄️', '☁️', '🔒', '🔑', '🛡️',
      '📡', '🔌', '💾', '📦', '🧱', '🔗', '🐛', '🧬',
    ],
  },
  {
    id: 'nature',
    labelKey: 'emoji.nature',
    icon: '🌿',
    emojis: [
      '🌿', '🌱', '🍀', '🌲', '🌸', '🌻', '🍁', '🌊',
      '☀️', '🌙', '❄️', '☕', '🍵', '🍎', '🍊', '🍋',
      '🐱', '🐶', '🦊', '🦉', '🐝', '🦋', '🐢', '🐳',
    ],
  },
  {
    id: 'symbols',
    labelKey: 'emoji.symbols',
    icon: '❤️',
    emojis: [
      '❤️', '🧡', '💛', '💚', '💙', '💜', '🤍', '🖤',
      '❗', '❓', '⚠️', 'ℹ️', '➡️', '🔄', '🔁', '➕',
      '🏠', '🏢', '✈️', '🚗', '💰', '🛒', '🎁', '🔔',
    ],
  },
];

export interface EmojiPickerProps {
  selected?: string;
  compact?: boolean;
  onSelect: (emoji: string) => void;
  onClear?: () => void;
}

export function EmojiPicker({ selected, compact = false, onSelect, onClear }: EmojiPickerProps) {
  const t = useTranslator();
  const [categoryId, setCategoryId] = useState<EmojiCategory['id']>('notes');
  const activeCategory =
    EMOJI_CATEGORIES.find((category) => category.id === categoryId) ?? EMOJI_CATEGORIES[0]!;

  return (
    <div
      role="group"
      aria-label={t('emoji.pickerLabel')}
      className={`rounded-xl border border-line-strong/35 bg-elevated shadow-sm ${
        compact ? 'p-1.5' : 'p-2.5'
      }`}
    >
      <div className="mb-1.5 flex items-center justify-between gap-1">
        <div className="flex items-center gap-0.5 overflow-x-auto">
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
                onClick={() => setCategoryId(category.id)}
                className={`flex shrink-0 cursor-pointer items-center justify-center rounded-lg transition-colors ${
                  compact ? 'h-6 w-6 text-sm' : 'h-7 w-7 text-base'
                } ${active ? 'bg-primary/15 ring-1 ring-primary/40' : 'hover:bg-ink/8'}`}
              >
                <span aria-hidden="true">{category.icon}</span>
              </button>
            );
          })}
        </div>

        {onClear && selected?.trim() && (
          <button
            type="button"
            onClick={onClear}
            className="btn btn--text h-6 shrink-0 px-1.5 text-xs text-muted"
          >
            {t('notebooks.iconClear')}
          </button>
        )}
      </div>

      <div
        className={`grid gap-0.5 overflow-y-auto ${
          compact ? 'max-h-32 grid-cols-6' : 'max-h-40 grid-cols-8'
        }`}
      >
        {activeCategory.emojis.map((emoji) => {
          const isSelected = selected?.trim() === emoji;
          return (
            <button
              key={emoji}
              type="button"
              aria-label={emoji}
              onClick={() => onSelect(emoji)}
              className={`flex cursor-pointer items-center justify-center rounded-lg transition-colors ${
                compact ? 'h-7 text-base' : 'h-8 text-lg'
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
  );
}
