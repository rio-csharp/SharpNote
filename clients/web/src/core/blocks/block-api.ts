import type {
  ApplyBlockOpsRequest as ApiApplyBlockOpsRequest,
  ApplyBlockOpsResponse as ApiApplyBlockOpsResponse,
  BlockOpRequest as ApiBlockOpRequest,
  BlockOpResultResponse,
  BlockResponse as ApiBlockResponse,
  ImportPageNativeRequest,
  ImportPageMarkdownRequest as ApiImportPageMarkdownRequest,
  RekeyedBlockResponse,
} from '@core/api';
import { httpClient } from '../http/http-client';
import { notebookCodeHeaders } from '../notebooks/notebook-api';

export type BlockType =
  | 'paragraph'
  | 'heading'
  | 'quote'
  | 'callout'
  | 'toggle'
  | 'bulleted-list'
  | 'numbered-list'
  | 'todo'
  | 'code'
  | 'divider'
  | 'table'
  | 'image'
  | 'audio'
  | 'math'
  | 'footnote';

export type PaletteColor = 'primary' | 'info' | 'success' | 'warning' | 'danger' | 'muted';

export type CalloutVariant = 'note' | 'tip' | 'important' | 'warning' | 'caution';

export type TableColumnAlignment = 'none' | 'left' | 'center' | 'right';

export type SimpleMarkKind =
  | 'bold'
  | 'italic'
  | 'underline'
  | 'strike'
  | 'code'
  | 'kbd'
  | 'sup'
  | 'sub'
  | 'math'
  | 'pronunciation';

export type BlockMark =
  | { kind: SimpleMarkKind }
  | { kind: 'link'; href: string }
  | { kind: 'audio'; href: string }
  | { kind: 'audioButton'; href: string }
  | { kind: 'color'; name: PaletteColor }
  | { kind: 'highlight'; name: PaletteColor }
  | { kind: 'footnoteRef'; id: string };

export interface BlockSpan {
  text: string;
  marks: BlockMark[];
}

export interface ParagraphContent {
  spans: BlockSpan[];
}

export interface HeadingContent {
  level: 1 | 2 | 3 | 4 | 5 | 6;
  spans: BlockSpan[];
}

export interface QuoteContent {
  spans: BlockSpan[];
}

export interface CalloutContent {
  variant: CalloutVariant;
  spans: BlockSpan[];
}

export interface ToggleContent {
  spans: BlockSpan[];
}

export interface BulletedListContent {
  spans: BlockSpan[];
}

export interface NumberedListContent {
  spans: BlockSpan[];
  start?: number | null;
}

export interface TodoContent {
  checked: boolean;
  spans: BlockSpan[];
}

export interface CodeContent {
  code: string;
  language: string;
  caption?: string | null;
}

export type DividerContent = Record<string, never>;

export interface TableContent {
  alignments: TableColumnAlignment[];
  header?: BlockSpan[][] | null;
  rows: BlockSpan[][][];
}

export interface ImageContent {
  url: string;
  alt?: string | null;
  caption?: string | null;
}

export interface AudioContent {
  url: string;
  title?: string | null;
  subtitleUrl?: string | null;
  caption?: string | null;
}

export interface MathContent {
  expression: string;
}

export interface FootnoteContent {
  identifier: string;
  spans: BlockSpan[];
}

export type BlockContent =
  | ParagraphContent
  | HeadingContent
  | QuoteContent
  | CalloutContent
  | ToggleContent
  | BulletedListContent
  | NumberedListContent
  | TodoContent
  | CodeContent
  | DividerContent
  | TableContent
  | ImageContent
  | AudioContent
  | MathContent
  | FootnoteContent;

export type BlockResponse = Omit<ApiBlockResponse, 'type' | 'content'> & {
  type: BlockType;
  content: BlockContent;
};

export type BlockOpType = 'insert' | 'update' | 'move' | 'delete';

export type BlockOpRequest = Omit<ApiBlockOpRequest, 'op' | 'type' | 'content'> & {
  op: BlockOpType;
  type?: BlockType | null;
  content?: BlockContent | null;
};

export type ApplyBlockOpsRequest = Omit<ApiApplyBlockOpsRequest, 'ops'> & {
  ops: BlockOpRequest[];
};

export type BlockOpResult = Omit<BlockOpResultResponse, 'op'> & {
  op: BlockOpType;
};

export type RekeyedBlock = RekeyedBlockResponse;

export type ApplyBlockOpsResponse = Omit<ApiApplyBlockOpsResponse, 'results'> & {
  results: BlockOpResult[];
};

export type MarkdownImportMode = 'replace' | 'append';

export type ImportPageMarkdownRequest = Omit<ApiImportPageMarkdownRequest, 'mode'> & {
  mode: MarkdownImportMode;
};

export const CONTAINER_BLOCK_TYPES: ReadonlySet<BlockType> = new Set<BlockType>([
  'quote',
  'callout',
  'toggle',
  'bulleted-list',
  'numbered-list',
  'todo',
  'footnote',
]);

export const blockApi = {
  list(pageId: string, code?: string | null, signal?: AbortSignal): Promise<BlockResponse[]> {
    return httpClient.get<BlockResponse[]>(`/api/pages/${pageId}/blocks`, {
      headers: notebookCodeHeaders(code),
      auth: 'optional',
      signal,
    });
  },

  applyBatch(pageId: string, body: ApplyBlockOpsRequest): Promise<ApplyBlockOpsResponse> {
    return httpClient.post<ApplyBlockOpsResponse>(`/api/pages/${pageId}/blocks/batch`, body);
  },

  exportMarkdown(pageId: string, code?: string | null, signal?: AbortSignal): Promise<string> {
    return httpClient.getText(`/api/pages/${pageId}/markdown`, {
      headers: notebookCodeHeaders(code),
      auth: 'optional',
      signal,
    });
  },

  exportNative(pageId: string, code?: string | null): Promise<string> {
    return httpClient.getText(`/api/pages/${pageId}/native`, {
      headers: notebookCodeHeaders(code),
      auth: 'optional',
    });
  },

  importNative(pageId: string, body: ImportPageNativeRequest): Promise<BlockResponse[]> {
    return httpClient.post<BlockResponse[]>(`/api/pages/${pageId}/native`, body);
  },

  importMarkdown(pageId: string, body: ImportPageMarkdownRequest): Promise<BlockResponse[]> {
    return httpClient.post<BlockResponse[]>(`/api/pages/${pageId}/markdown`, body);
  },
};
