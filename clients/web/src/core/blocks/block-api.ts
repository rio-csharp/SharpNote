import { httpClient } from '../http/http-client';
import { NOTEBOOK_ACCESS_CODE_HEADER } from '../notebooks/notebook-api';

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
  | 'math';

export type BlockMark =
  | { kind: SimpleMarkKind }
  | { kind: 'link'; href: string }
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
  | MathContent
  | FootnoteContent;

export interface BlockResponse {
  id: string;
  parentBlockId: string | null;
  type: BlockType;
  content: BlockContent;
  sortKey: string;
  version: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export type BlockOpType = 'insert' | 'update' | 'move' | 'delete';

export interface BlockOpRequest {
  op: BlockOpType;
  blockId?: string | null;
  tempId?: string | null;
  type?: BlockType | null;
  parentBlockId?: string | null;
  afterBlockId?: string | null;
  content?: BlockContent | null;
  baseVersion?: number | null;
}

export interface ApplyBlockOpsRequest {
  ops: BlockOpRequest[];
}

export interface BlockOpResult {
  op: BlockOpType;
  blockId: string;
  tempId: string | null;
  sortKey: string | null;
  version: number | null;
}

export interface RekeyedBlock {
  blockId: string;
  sortKey: string;
}

export interface ApplyBlockOpsResponse {
  results: BlockOpResult[];
  rekeyed: RekeyedBlock[];
  pageUpdatedAtUtc: string;
}

export type MarkdownImportMode = 'replace' | 'append';

export interface ImportPageMarkdownRequest {
  markdown: string;
  mode: MarkdownImportMode;
}

export const CONTAINER_BLOCK_TYPES: ReadonlySet<BlockType> = new Set<BlockType>([
  'quote',
  'callout',
  'toggle',
  'bulleted-list',
  'numbered-list',
  'todo',
  'footnote',
]);

function codeHeaders(code?: string | null): Record<string, string> | undefined {
  return code ? { [NOTEBOOK_ACCESS_CODE_HEADER]: code } : undefined;
}

export const blockApi = {
  list(pageId: string, code?: string | null, signal?: AbortSignal): Promise<BlockResponse[]> {
    return httpClient.get<BlockResponse[]>(`/api/pages/${pageId}/blocks`, {
      headers: codeHeaders(code),
      signal,
    });
  },

  applyBatch(pageId: string, body: ApplyBlockOpsRequest): Promise<ApplyBlockOpsResponse> {
    return httpClient.post<ApplyBlockOpsResponse>(`/api/pages/${pageId}/blocks/batch`, body);
  },

  exportMarkdown(pageId: string, code?: string | null, signal?: AbortSignal): Promise<string> {
    return httpClient.getText(`/api/pages/${pageId}/markdown`, {
      headers: codeHeaders(code),
      signal,
    });
  },

  importMarkdown(pageId: string, body: ImportPageMarkdownRequest): Promise<BlockResponse[]> {
    return httpClient.post<BlockResponse[]>(`/api/pages/${pageId}/markdown`, body);
  },
};
