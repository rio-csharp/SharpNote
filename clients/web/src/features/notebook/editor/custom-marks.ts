import { Mark, Node, ReactNodeViewRenderer } from '@tiptap/react';
import type { PaletteColor } from '@core/blocks/block-api';
import { InlineAudioButtonView } from './AudioViews';
import { InlineMathView } from './MathViews';

export const PALETTE_COLORS: readonly PaletteColor[] = [
  'primary',
  'info',
  'success',
  'warning',
  'danger',
  'muted',
];

export const KbdMark = Mark.create({
  name: 'kbd',

  parseHTML() {
    return [{ tag: 'kbd' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['kbd', { ...HTMLAttributes, class: 'sn-kbd' }, 0];
  },
});

export const TextColorMark = Mark.create({
  name: 'textColor',

  addAttributes() {
    return {
      name: {
        default: 'primary',
        parseHTML: (el) => el.getAttribute('data-text-color') ?? 'primary',
        renderHTML: (attrs: { name?: string }) => ({
          'data-text-color': attrs.name ?? 'primary',
          class: `sn-color-${attrs.name ?? 'primary'}`,
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'span[data-text-color]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['span', HTMLAttributes, 0];
  },
});

export const TextHighlightMark = Mark.create({
  name: 'textHighlight',

  addAttributes() {
    return {
      name: {
        default: 'warning',
        parseHTML: (el) => el.getAttribute('data-text-highlight') ?? 'warning',
        renderHTML: (attrs: { name?: string }) => ({
          'data-text-highlight': attrs.name ?? 'warning',
          class: `sn-hl-${attrs.name ?? 'warning'}`,
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'mark[data-text-highlight]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['mark', HTMLAttributes, 0];
  },
});

export const FootnoteRefMark = Mark.create({
  name: 'footnoteRef',

  addAttributes() {
    return {
      id: {
        default: '1',
        parseHTML: (el) => el.getAttribute('data-footnote-ref') ?? '1',
        renderHTML: (attrs: { id?: string }) => ({
          'data-footnote-ref': attrs.id ?? '1',
          class: 'sn-fn-ref',
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'sup[data-footnote-ref]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['sup', HTMLAttributes, 0];
  },
});

export const InlineMathNode = Node.create({
  name: 'inlineMath',
  group: 'inline',
  inline: true,
  atom: true,

  addAttributes() {
    return {
      expression: {
        default: '',
        parseHTML: (el) => el.getAttribute('data-latex') ?? '',
        renderHTML: (attrs: { expression?: string }) => ({
          'data-latex': attrs.expression ?? '',
        }),
      },
      audioButtonHref: {
        default: null,
        parseHTML: (el) => el.getAttribute('data-audio-button-href'),
        renderHTML: (attrs: { audioButtonHref?: string | null }) =>
          attrs.audioButtonHref ? { 'data-audio-button-href': attrs.audioButtonHref } : {},
      },
    };
  },

  parseHTML() {
    return [{ tag: 'span[data-inline-math]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['span', { ...HTMLAttributes, 'data-inline-math': '' }];
  },

  addNodeView() {
    return ReactNodeViewRenderer(InlineMathView);
  },
});

export const WordPronunciationMark = Mark.create({
  name: 'wordPronunciation',

  parseHTML() {
    return [{ tag: 'span[data-pronunciation]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['span', { ...HTMLAttributes, 'data-pronunciation': '', class: 'sn-pronunciation' }, 0];
  },
});

export const AudioTextMark = Mark.create({
  name: 'audioMark',

  addAttributes() {
    return {
      href: {
        default: '',
        parseHTML: (el) => el.getAttribute('data-audio-href') ?? '',
        renderHTML: (attrs: { href?: string }) => ({
          'data-audio-href': attrs.href ?? '',
          class: 'sn-audio-mark',
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'span[data-audio-href]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['span', HTMLAttributes, 0];
  },
});

export const InlineAudioButtonNode = Node.create({
  name: 'inlineAudioButton',
  group: 'inline',
  inline: true,
  atom: true,

  addAttributes() {
    return {
      href: {
        default: '',
        parseHTML: (el) => el.getAttribute('data-audio-button-href') ?? '',
        renderHTML: (attrs: { href?: string }) => ({
          'data-audio-button-href': attrs.href ?? '',
        }),
      },
      text: {
        default: '🔊',
        parseHTML: (el) => el.getAttribute('data-audio-button-text') ?? '🔊',
        renderHTML: (attrs: { text?: string }) => ({
          'data-audio-button-text': attrs.text ?? '🔊',
        }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'span[data-audio-button-href]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['span', HTMLAttributes];
  },

  addNodeView() {
    return ReactNodeViewRenderer(InlineAudioButtonView);
  },
});
