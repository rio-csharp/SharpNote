import type { Extensions } from '@tiptap/react';
import Placeholder from '@tiptap/extension-placeholder';
import Subscript from '@tiptap/extension-subscript';
import Superscript from '@tiptap/extension-superscript';
import { Table, TableRow } from '@tiptap/extension-table';
import TaskItem from '@tiptap/extension-task-item';
import TaskList from '@tiptap/extension-task-list';
import StarterKit from '@tiptap/starter-kit';
import { BlockIdExtension } from './block-id-extension';
import { HeadingFoldExtension } from './heading-fold-extension';
import {
  AudioTextMark,
  FootnoteRefMark,
  InlineAudioButtonNode,
  InlineMathNode,
  KbdMark,
  TextColorMark,
  TextHighlightMark,
  WordPronunciationMark,
} from './custom-marks';
import {
  AudioBlockNode,
  CalloutNode,
  CodeBlockExtension,
  FootnoteBlockNode,
  ImageBlockNode,
  MathBlockNode,
  TableCellAligned,
  TableHeaderAligned,
  ToggleBlockNode,
  ToggleSummaryNode,
} from './custom-nodes';

export interface EditorExtensionOptions {
  getPlaceholder: () => string;
  getExpandLabel: () => string;
  getCollapseLabel: () => string;
}

export function createEditorExtensions(options: EditorExtensionOptions): Extensions {
  return [
    StarterKit.configure({
      codeBlock: false,
      heading: { levels: [1, 2, 3, 4, 5, 6] },
      link: {
        openOnClick: 'whenNotEditable',
        autolink: true,
        HTMLAttributes: {
          rel: 'noopener noreferrer',
          target: '_blank',
        },
      },
    }),
    Subscript,
    Superscript,
    TaskList,
    TaskItem.configure({
      nested: true,
    }),
    Table.configure({
      resizable: false,
    }),
    TableRow,
    TableHeaderAligned,
    TableCellAligned,
    CodeBlockExtension,
    CalloutNode,
    ToggleSummaryNode,
    ToggleBlockNode,
    FootnoteBlockNode,
    ImageBlockNode,
    AudioBlockNode,
    MathBlockNode,
    KbdMark,
    TextColorMark,
    TextHighlightMark,
    FootnoteRefMark,
    WordPronunciationMark,
    AudioTextMark,
    InlineMathNode,
    InlineAudioButtonNode,
    BlockIdExtension,
    HeadingFoldExtension.configure({
      getExpandLabel: options.getExpandLabel,
      getCollapseLabel: options.getCollapseLabel,
    }),
    Placeholder.configure({
      placeholder: () => options.getPlaceholder(),
    }),
  ];
}
