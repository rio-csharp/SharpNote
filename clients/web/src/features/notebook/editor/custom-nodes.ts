import { Node, ReactNodeViewRenderer } from '@tiptap/react';
import CodeBlockLowlight from '@tiptap/extension-code-block-lowlight';
import { TableCell, TableHeader } from '@tiptap/extension-table';
import { common, createLowlight } from 'lowlight';
import { CodeBlockNodeView } from './CodeBlockView';
import {
  CalloutNodeView,
  FootnoteBlockView,
  ToggleBlockView,
} from './ContainerNodeViews';
import { AudioBlockView } from './AudioViews';
import { ImageBlockView } from './ImageBlockView';
import { MathBlockView } from './MathViews';

const lowlight = createLowlight(common);
lowlight.register('mermaid', () => ({ contains: [] }));
lowlight.register('tree', () => ({ contains: [] }));
lowlight.register('filetree', () => ({ contains: [] }));
lowlight.register('directory-tree', () => ({ contains: [] }));

export const CalloutNode = Node.create({
  name: 'callout',
  group: 'block',
  content: 'block+',
  defining: true,

  addAttributes() {
    return {
      variant: {
        default: 'note',
        parseHTML: (el) => el.getAttribute('data-callout-variant') ?? 'note',
        renderHTML: (attrs: { variant?: string }) => ({
          'data-callout-variant': attrs.variant ?? 'note',
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-callout-variant]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', HTMLAttributes, 0];
  },

  addNodeView() {
    return ReactNodeViewRenderer(CalloutNodeView);
  },
});

export const ToggleSummaryNode = Node.create({
  name: 'toggleSummary',
  content: 'inline*',
  defining: true,

  parseHTML() {
    return [{ tag: 'summary' }, { tag: 'div.sn-toggle__summary' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', { ...HTMLAttributes, class: 'sn-toggle__summary' }, 0];
  },

  addKeyboardShortcuts() {
    return {
      Enter: () => {
        const { state, view } = this.editor;
        const { $from } = state.selection;
        if ($from.parent.type.name !== 'toggleSummary') {
          return false;
        }
        const toggleDepth = $from.depth - 1;
        const toggleNode = $from.node(toggleDepth);
        if (toggleNode.type.name !== 'toggleBlock') {
          return false;
        }
        const summaryEndPos = $from.after();
        if (toggleNode.childCount > 1) {
          return this.editor.commands.setTextSelection(summaryEndPos + 1);
        }
        const paragraphType = state.schema.nodes['paragraph'];
        if (!paragraphType) {
          return false;
        }
        const tr = state.tr.insert(summaryEndPos, paragraphType.create());
        view.dispatch(tr);
        return this.editor.commands.setTextSelection(summaryEndPos + 1);
      },
    };
  },
});

export const ToggleBlockNode = Node.create({
  name: 'toggleBlock',
  group: 'block',
  content: 'toggleSummary block*',
  defining: true,

  parseHTML() {
    return [{ tag: 'details' }, { tag: 'div[data-toggle-block]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', { ...HTMLAttributes, 'data-toggle-block': '' }, 0];
  },

  addNodeView() {
    return ReactNodeViewRenderer(ToggleBlockView);
  },
});

export const FootnoteBlockNode = Node.create({
  name: 'footnoteBlock',
  group: 'block',
  content: 'block+',
  defining: true,

  addAttributes() {
    return {
      identifier: {
        default: '1',
        parseHTML: (el) => el.getAttribute('data-footnote-id') ?? '1',
        renderHTML: (attrs: { identifier?: string }) => ({
          'data-footnote-id': attrs.identifier ?? '1',
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-footnote-id]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', HTMLAttributes, 0];
  },

  addNodeView() {
    return ReactNodeViewRenderer(FootnoteBlockView);
  },
});

export const CodeBlockExtension = CodeBlockLowlight.extend({
  addAttributes() {
    return {
      ...this.parent?.(),
      language: {
        default: 'text',
      },
      caption: {
        default: null,
        parseHTML: (el) => el.getAttribute('data-caption'),
        renderHTML: (attrs: { caption?: string | null }) =>
          attrs.caption ? { 'data-caption': attrs.caption } : {},
      },
    };
  },

  addKeyboardShortcuts() {
    return {
      Tab: () => {
        if (!this.editor.isActive('codeBlock')) {
          return false;
        }
        return this.editor.commands.insertContent('\t');
      },
      'Shift-Tab': () => {
        if (!this.editor.isActive('codeBlock')) {
          return false;
        }
        const { state, view } = this.editor;
        const { $from } = state.selection;
        const blockStart = $from.start();
        const textBeforeCursor = state.doc.textBetween(blockStart, $from.pos, '\n', '\n');
        const lastNewline = textBeforeCursor.lastIndexOf('\n');
        const lineStart = blockStart + lastNewline + 1;
        const linePrefix = state.doc.textBetween(lineStart, Math.min(lineStart + 2, $from.end()));

        if (linePrefix.startsWith('\t')) {
          view.dispatch(state.tr.delete(lineStart, lineStart + 1));
          return true;
        }
        if (linePrefix.startsWith('  ')) {
          view.dispatch(state.tr.delete(lineStart, lineStart + 2));
          return true;
        }
        if (linePrefix.startsWith(' ')) {
          view.dispatch(state.tr.delete(lineStart, lineStart + 1));
          return true;
        }
        return false;
      },
    };
  },

  addNodeView() {
    return ReactNodeViewRenderer(CodeBlockNodeView);
  },
}).configure({
  lowlight,
  defaultLanguage: 'text',
});

export const ImageBlockNode = Node.create({
  name: 'imageBlock',
  group: 'block',
  atom: true,

  addAttributes() {
    return {
      url: { default: '' },
      alt: { default: null },
      caption: { default: null },
    };
  },

  parseHTML() {
    return [{ tag: 'figure[data-image-block]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['figure', { ...HTMLAttributes, 'data-image-block': '' }];
  },

  addNodeView() {
    return ReactNodeViewRenderer(ImageBlockView);
  },
});

export const AudioBlockNode = Node.create({
  name: 'audioBlock',
  group: 'block',
  atom: true,

  addAttributes() {
    return {
      url: { default: '' },
      title: { default: null },
      subtitleUrl: { default: null },
      caption: { default: null },
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-audio-block]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', { ...HTMLAttributes, 'data-audio-block': '' }];
  },

  addNodeView() {
    return ReactNodeViewRenderer(AudioBlockView);
  },
});

export const MathBlockNode = Node.create({
  name: 'mathBlock',
  group: 'block',
  atom: true,

  addAttributes() {
    return {
      expression: { default: '' },
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-math-block]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', { ...HTMLAttributes, 'data-math-block': '' }];
  },

  addNodeView() {
    return ReactNodeViewRenderer(MathBlockView);
  },
});

export const TableHeaderAligned = TableHeader.extend({
  content: 'paragraph+',

  addAttributes() {
    return {
      ...this.parent?.(),
      align: {
        default: 'none',
        parseHTML: (el) => el.getAttribute('data-align') ?? (el.style.textAlign || 'none'),
        renderHTML: (attrs: { align?: string }) => {
          const align = attrs.align ?? 'none';
          return align === 'none'
            ? { 'data-align': 'none' }
            : { 'data-align': align, style: `text-align: ${align}` };
        },
      },
    };
  },
});

export const TableCellAligned = TableCell.extend({
  content: 'paragraph+',

  addAttributes() {
    return {
      ...this.parent?.(),
      align: {
        default: 'none',
        parseHTML: (el) => el.getAttribute('data-align') ?? (el.style.textAlign || 'none'),
        renderHTML: (attrs: { align?: string }) => {
          const align = attrs.align ?? 'none';
          return align === 'none'
            ? { 'data-align': 'none' }
            : { 'data-align': align, style: `text-align: ${align}` };
        },
      },
    };
  },
});
