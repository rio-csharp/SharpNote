import type { Editor } from '@tiptap/react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslator, type MessageKey } from '@core/i18n/translator';

interface SlashCommandItem {
  id: string;
  labelKey: MessageKey;
  keywords: string;
  badge: string;
  run: (editor: Editor) => void;
}

const SLASH_ITEMS: readonly SlashCommandItem[] = [
  {
    id: 'paragraph',
    labelKey: 'editor.blockParagraph',
    keywords: 'paragraph text p 正文 段落',
    badge: 'P',
    run: (editor) => editor.chain().focus().setParagraph().run(),
  },
  {
    id: 'h1',
    labelKey: 'editor.blockH1',
    keywords: 'h1 heading1 title 标题 一级',
    badge: 'H1',
    run: (editor) => editor.chain().focus().setHeading({ level: 1 }).run(),
  },
  {
    id: 'h2',
    labelKey: 'editor.blockH2',
    keywords: 'h2 heading2 标题 二级',
    badge: 'H2',
    run: (editor) => editor.chain().focus().setHeading({ level: 2 }).run(),
  },
  {
    id: 'h3',
    labelKey: 'editor.blockH3',
    keywords: 'h3 heading3 标题 三级',
    badge: 'H3',
    run: (editor) => editor.chain().focus().setHeading({ level: 3 }).run(),
  },
  {
    id: 'bullet',
    labelKey: 'editor.blockBulletList',
    keywords: 'ul bullet list 无序 列表',
    badge: '•',
    run: (editor) => editor.chain().focus().toggleBulletList().run(),
  },
  {
    id: 'numbered',
    labelKey: 'editor.blockNumberedList',
    keywords: 'ol numbered ordered list 有序 列表',
    badge: '1.',
    run: (editor) => editor.chain().focus().toggleOrderedList().run(),
  },
  {
    id: 'todo',
    labelKey: 'editor.blockTodo',
    keywords: 'todo task checkbox 待办 任务',
    badge: '☑',
    run: (editor) => editor.chain().focus().toggleTaskList().run(),
  },
  {
    id: 'quote',
    labelKey: 'editor.blockQuote',
    keywords: 'quote blockquote 引用',
    badge: '❝',
    run: (editor) => editor.chain().focus().toggleBlockquote().run(),
  },
  {
    id: 'callout',
    labelKey: 'editor.blockCallout',
    keywords: 'callout alert note tip warning 提示 警告',
    badge: '!',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'callout',
          attrs: { variant: 'note' },
          content: [{ type: 'paragraph' }],
        })
        .run(),
  },
  {
    id: 'toggle',
    labelKey: 'editor.blockToggle',
    keywords: 'toggle details collapse 折叠',
    badge: '▸',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'toggleBlock',
          content: [{ type: 'toggleSummary' }, { type: 'paragraph' }],
        })
        .run(),
  },
  {
    id: 'code',
    labelKey: 'editor.blockCode',
    keywords: 'code snippet pre 代码',
    badge: '</>',
    run: (editor) => editor.chain().focus().toggleCodeBlock().run(),
  },
  {
    id: 'mermaid',
    labelKey: 'editor.blockMermaid',
    keywords: 'mermaid diagram flowchart sequence chart 图表 流程图 时序图',
    badge: '◇',
    run: (editor) =>
      editor.isActive('codeBlock')
        ? editor.chain().focus().updateAttributes('codeBlock', { language: 'mermaid' }).run()
        : editor.chain().focus().toggleCodeBlock({ language: 'mermaid' }).run(),
  },
  {
    id: 'tree',
    labelKey: 'editor.blockTree',
    keywords: 'tree directory folder filetree structure 目录树 文件树 结构',
    badge: '├─',
    run: (editor) =>
      editor.isActive('codeBlock')
        ? editor.chain().focus().updateAttributes('codeBlock', { language: 'tree' }).run()
        : editor.chain().focus().toggleCodeBlock({ language: 'tree' }).run(),
  },
  {
    id: 'table',
    labelKey: 'editor.blockTable',
    keywords: 'table grid 表格',
    badge: '⊞',
    run: (editor) =>
      editor.chain().focus().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run(),
  },
  {
    id: 'divider',
    labelKey: 'editor.blockDivider',
    keywords: 'divider hr rule line 分割线',
    badge: '—',
    run: (editor) => editor.chain().focus().setHorizontalRule().run(),
  },
  {
    id: 'image',
    labelKey: 'editor.blockImage',
    keywords: 'image img picture photo 图片',
    badge: 'IMG',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'imageBlock',
          attrs: { url: '', alt: null, caption: null },
        })
        .run(),
  },
  {
    id: 'audio',
    labelKey: 'editor.blockAudio',
    keywords: 'audio mp3 sound player subtitle 音频 播放器 字幕',
    badge: '♪',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'audioBlock',
          attrs: { url: '', title: null, subtitleUrl: null, caption: null },
        })
        .run(),
  },
  {
    id: 'speaker',
    labelKey: 'editor.inlineAudioButton',
    keywords: 'speaker sound audio button voice 小喇叭 发音 按钮',
    badge: '🔊',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'inlineAudioButton',
          attrs: { href: '' },
        })
        .run(),
  },
  {
    id: 'math',
    labelKey: 'editor.blockMath',
    keywords: 'math latex katex formula 公式 数学',
    badge: '∑',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'mathBlock',
          attrs: { expression: '' },
        })
        .run(),
  },
  {
    id: 'footnote',
    labelKey: 'editor.blockFootnote',
    keywords: 'footnote fn 脚注',
    badge: '[^]',
    run: (editor) =>
      editor
        .chain()
        .focus()
        .insertContent({
          type: 'footnoteBlock',
          attrs: { identifier: '1' },
          content: [{ type: 'paragraph' }],
        })
        .run(),
  },
];

interface SlashState {
  from: number;
  to: number;
  query: string;
  top: number;
  left: number;
}

export interface SlashCommandMenuProps {
  editor: Editor;
  containerRef: React.RefObject<HTMLDivElement | null>;
}

export function SlashCommandMenu({ editor, containerRef }: SlashCommandMenuProps) {
  const t = useTranslator();
  const [slash, setSlash] = useState<SlashState | null>(null);
  const [activeIndex, setActiveIndex] = useState(0);
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const filtered = useMemo(() => {
    if (!slash) return [];
    const q = slash.query.trim().toLowerCase();
    if (!q) return SLASH_ITEMS;
    return SLASH_ITEMS.filter(
      (item) =>
        t(item.labelKey).toLowerCase().includes(q) || item.keywords.toLowerCase().includes(q),
    );
  }, [slash, t]);

  useEffect(() => {
    const updateSlash = () => {
      if (editor.isDestroyed || !editor.isInitialized || !editor.isEditable || !editor.state.selection.empty) {
        setSlash(null);
        return;
      }

      const { $from } = editor.state.selection;
      if ($from.parent.type.name !== 'paragraph' || editor.isActive('table')) {
        setSlash(null);
        return;
      }

      const textBefore = $from.parent.textBetween(0, $from.parentOffset, '\uFFFC', '\uFFFC');
      const match = /(?:^|\s)\/([^\s/]*)$/.exec(textBefore);
      if (!match) {
        setSlash(null);
        return;
      }

      const query = match[1] ?? '';
      const slashOffset = match[0].startsWith('/') ? 0 : 1;
      const from = $from.pos - (match[0].length - slashOffset);
      const to = $from.pos;

      const container = containerRef.current;
      if (!container) {
        return;
      }
      const containerRect = container.getBoundingClientRect();
      const coords = editor.view.coordsAtPos($from.pos);

      setSlash({
        from,
        to,
        query,
        top: coords.bottom - containerRect.top + 6,
        left: Math.max(0, Math.min(coords.left - containerRect.left, containerRect.width - 240)),
      });
      setActiveIndex(0);
    };

    const closeSlash = () => setSlash(null);

    editor.on('selectionUpdate', updateSlash);
    editor.on('update', updateSlash);
    editor.on('blur', closeSlash);
    return () => {
      editor.off('selectionUpdate', updateSlash);
      editor.off('update', updateSlash);
      editor.off('blur', closeSlash);
    };
  }, [editor, containerRef]);

  useEffect(() => {
    if (!slash) {
      return;
    }

    const onKeyDown = (event: KeyboardEvent) => {
      if (editor.isDestroyed || !editor.isFocused) {
        return;
      }
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        setSlash(null);
        return;
      }
      if (filtered.length === 0) {
        return;
      }
      if (event.key === 'ArrowDown') {
        event.preventDefault();
        event.stopPropagation();
        setActiveIndex((idx) => (idx + 1) % filtered.length);
      } else if (event.key === 'ArrowUp') {
        event.preventDefault();
        event.stopPropagation();
        setActiveIndex((idx) => (idx - 1 + filtered.length) % filtered.length);
      } else if (event.key === 'Enter' && !event.isComposing && event.keyCode !== 229) {
        event.preventDefault();
        event.stopPropagation();
        const chosen = filtered[activeIndex] ?? filtered[0];
        if (chosen) {
          editor.chain().focus().deleteRange({ from: slash.from, to: slash.to }).run();
          chosen.run(editor);
          setSlash(null);
        }
      }
    };

    window.addEventListener('keydown', onKeyDown, true);
    return () => window.removeEventListener('keydown', onKeyDown, true);
  }, [slash, filtered, activeIndex, editor]);

  useEffect(() => {
    if (!slash) {
      return;
    }
    itemRefs.current[activeIndex]?.scrollIntoView({ block: 'nearest' });
  }, [slash, activeIndex]);

  useEffect(() => {
    if (editor.isDestroyed || !editor.isInitialized) {
      return;
    }
    const dom = editor.view.dom;
    if (!slash) {
      dom.removeAttribute('aria-controls');
      dom.removeAttribute('aria-activedescendant');
      return;
    }
    dom.setAttribute('aria-controls', 'slash-command-listbox');
    const activeItem = filtered[activeIndex];
    if (activeItem) {
      dom.setAttribute('aria-activedescendant', `slash-option-${activeItem.id}`);
    } else {
      dom.removeAttribute('aria-activedescendant');
    }
    return () => {
      dom.removeAttribute('aria-controls');
      dom.removeAttribute('aria-activedescendant');
    };
  }, [editor, slash, filtered, activeIndex]);

  if (!slash) {
    return null;
  }

  return (
    <div
      id="slash-command-listbox"
      role="listbox"
      aria-label={t('editor.slashHeading')}
      style={{ top: slash.top, left: slash.left }}
      className="menu-pop absolute z-30 max-h-72 w-60 overflow-y-auto rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
    >
      {filtered.length === 0 ? (
        <p className="px-2.5 py-2 text-xs text-muted">{t('editor.slashEmpty')}</p>
      ) : (
        filtered.map((item, idx) => (
          <button
            key={item.id}
            id={`slash-option-${item.id}`}
            ref={(el) => {
              itemRefs.current[idx] = el;
            }}
            type="button"
            role="option"
            aria-selected={idx === activeIndex}
            onMouseDown={(e) => {
              e.preventDefault();
              editor.chain().focus().deleteRange({ from: slash.from, to: slash.to }).run();
              item.run(editor);
              setSlash(null);
            }}
            onMouseEnter={() => setActiveIndex(idx)}
            className={`flex w-full cursor-pointer items-center gap-2.5 rounded-xl px-2.5 py-1.5 text-left text-xs transition-colors ${
              idx === activeIndex ? 'bg-primary/14 text-primary' : 'text-ink hover:bg-ink/5'
            }`}
          >
            <span className="flex h-6 w-7 shrink-0 items-center justify-center rounded-md bg-ink/6 font-mono text-[0.6875rem] font-semibold">
              {item.badge}
            </span>
            <span className="truncate font-medium">{t(item.labelKey)}</span>
          </button>
        ))
      )}
    </div>
  );
}
