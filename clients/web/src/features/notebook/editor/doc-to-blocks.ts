import type { Schema } from '@tiptap/pm/model';
import type { JSONContent } from '@tiptap/react';
import {
  CONTAINER_BLOCK_TYPES,
  type AudioContent,
  type BlockContent,
  type BlockSpan,
  type BlockType,
  type CodeContent,
  type ImageContent,
  type TableColumnAlignment,
  type TableContent,
} from '@core/blocks/block-api';
import { blocksToDoc } from './blocks-to-doc';
import {
  clampHeadingLevel,
  createTempBlockId,
  getAttr,
  getStringAttr,
  inlineNodesToSpans,
  normalizeAlignment,
  normalizeCalloutVariant,
  spansToPlainText,
} from './span-adapter';

export interface LocalBlock {
  id: string;
  parentId: string | null;
  type: BlockType;
  content: BlockContent;
}

export interface NativeDocumentNode {
  type: BlockType;
  content: BlockContent;
  children: NativeDocumentNode[];
}

export interface NativeDocumentPayload {
  schemaVersion: 1;
  blocks: NativeDocumentNode[];
}

export interface OutlineItem {
  id: string;
  level: 1 | 2 | 3 | 4 | 5 | 6;
  text: string;
}

function extractId(node: JSONContent, usedIds: Set<string>): string {
  const raw = getStringAttr(node.attrs, 'blockId').trim();
  if (raw && !usedIds.has(raw)) {
    usedIds.add(raw);
    return raw;
  }
  let generated = createTempBlockId();
  while (usedIds.has(generated)) {
    generated = createTempBlockId();
  }
  usedIds.add(generated);
  return generated;
}

function extractCellSpans(cellNode: JSONContent): BlockSpan[] {
  const paragraphs = cellNode.content ?? [];
  if (paragraphs.length === 0) {
    return [];
  }
  const allSpans: BlockSpan[] = [];
  for (let i = 0; i < paragraphs.length; i += 1) {
    const p = paragraphs[i];
    if (!p) continue;
    const spans = inlineNodesToSpans(p.content);
    if (i > 0 && allSpans.length > 0) {
      allSpans.push({ text: '\n', marks: [] });
    }
    allSpans.push(...spans);
  }
  return allSpans;
}

function extractTableContent(node: JSONContent): TableContent {
  const rowNodes = (node.content ?? []).filter((n) => n.type === 'tableRow');
  const firstRow = rowNodes[0];
  if (!firstRow) {
    return { alignments: ['none'], header: null, rows: [[[]]] };
  }

  const colCount = Math.max(...rowNodes.map((r) => (r.content ?? []).length), 1);

  const firstCells = firstRow.content ?? [];
  const alignments: TableColumnAlignment[] = Array.from({ length: colCount }, (_, i) =>
    normalizeAlignment(getAttr(firstCells[i]?.attrs, 'align')),
  );

  const firstRowIsHeader =
    firstCells.length > 0 && firstCells.every((cell) => cell.type === 'tableHeader');

  let header: BlockSpan[][] | null = null;
  let bodyRowStart = 0;

  if (firstRowIsHeader) {
    header = Array.from({ length: colCount }, (_, i) => {
      const cell = firstCells[i];
      return cell ? extractCellSpans(cell) : [];
    });
    bodyRowStart = 1;
  }

  const rows: BlockSpan[][][] = [];
  for (let r = bodyRowStart; r < rowNodes.length; r += 1) {
    const rowNode = rowNodes[r];
    if (!rowNode) continue;
    const cells = rowNode.content ?? [];
    rows.push(
      Array.from({ length: colCount }, (_, i) => {
        const cell = cells[i];
        return cell ? extractCellSpans(cell) : [];
      }),
    );
  }

  return {
    alignments,
    header,
    rows,
  };
}

function extractContainerBlock(
  node: JSONContent,
  type: BlockType,
  parentId: string | null,
  makeContent: (spans: BlockSpan[]) => BlockContent,
  out: LocalBlock[],
  usedIds: Set<string>,
): void {
  const id = extractId(node, usedIds);
  const children = node.content ?? [];
  let spans: BlockSpan[] = [];
  let childStartIndex = 0;

  const firstChild = children[0];
  if (firstChild?.type === 'paragraph') {
    spans = inlineNodesToSpans(firstChild.content);
    childStartIndex = 1;
  }

  out.push({
    id,
    parentId,
    type,
    content: makeContent(spans),
  });

  if (CONTAINER_BLOCK_TYPES.has(type)) {
    for (let i = childStartIndex; i < children.length; i += 1) {
      const child = children[i];
      if (child) {
        walkNode(child, id, out, usedIds);
      }
    }
  }
}

function walkNode(
  node: JSONContent,
  parentId: string | null,
  out: LocalBlock[],
  usedIds: Set<string>,
): void {
  switch (node.type) {
    case 'paragraph': {
      const id = extractId(node, usedIds);
      out.push({
        id,
        parentId,
        type: 'paragraph',
        content: { spans: inlineNodesToSpans(node.content) },
      });
      return;
    }
    case 'heading': {
      const id = extractId(node, usedIds);
      out.push({
        id,
        parentId,
        type: 'heading',
        content: {
          level: clampHeadingLevel(getAttr(node.attrs, 'level')),
          spans: inlineNodesToSpans(node.content),
        },
      });
      return;
    }
    case 'blockquote':
      extractContainerBlock(node, 'quote', parentId, (spans) => ({ spans }), out, usedIds);
      return;
    case 'callout': {
      const variant = normalizeCalloutVariant(getAttr(node.attrs, 'variant'));
      extractContainerBlock(
        node,
        'callout',
        parentId,
        (spans) => ({ variant, spans }),
        out,
        usedIds,
      );
      return;
    }
    case 'toggleBlock': {
      const id = extractId(node, usedIds);
      const children = node.content ?? [];
      let spans: BlockSpan[] = [];
      let childStartIndex = 0;
      const firstChild = children[0];
      if (firstChild?.type === 'toggleSummary') {
        spans = inlineNodesToSpans(firstChild.content);
        childStartIndex = 1;
      }
      out.push({
        id,
        parentId,
        type: 'toggle',
        content: { spans },
      });
      for (let i = childStartIndex; i < children.length; i += 1) {
        const child = children[i];
        if (child) {
          walkNode(child, id, out, usedIds);
        }
      }
      return;
    }
    case 'footnoteBlock': {
      const rawIdentifier = getStringAttr(node.attrs, 'identifier').trim();
      const identifier = rawIdentifier.length > 0 ? rawIdentifier : '1';
      extractContainerBlock(
        node,
        'footnote',
        parentId,
        (spans) => ({ identifier, spans }),
        out,
        usedIds,
      );
      return;
    }
    case 'bulletList': {
      for (const item of node.content ?? []) {
        if (item.type === 'listItem') {
          extractContainerBlock(
            item,
            'bulleted-list',
            parentId,
            (spans) => ({ spans }),
            out,
            usedIds,
          );
        }
      }
      return;
    }
    case 'orderedList': {
      const rawListStart = getAttr(node.attrs, 'start');
      const listStart =
        typeof rawListStart === 'number' && rawListStart >= 1 ? Math.floor(rawListStart) : 1;
      const items = (node.content ?? []).filter((n) => n.type === 'listItem');
      items.forEach((item, index) => {
        const rawItemStart = getAttr(item.attrs, 'start');
        const itemStartAttr =
          typeof rawItemStart === 'number' && rawItemStart >= 1 ? Math.floor(rawItemStart) : null;
        const start =
          index === 0 ? (listStart !== 1 ? listStart : itemStartAttr) : itemStartAttr;
        extractContainerBlock(
          item,
          'numbered-list',
          parentId,
          (spans) => (start !== null ? { spans, start } : { spans }),
          out,
          usedIds,
        );
      });
      return;
    }
    case 'taskList': {
      for (const item of node.content ?? []) {
        if (item.type === 'taskItem') {
          const checked = Boolean(getAttr(item.attrs, 'checked'));
          extractContainerBlock(
            item,
            'todo',
            parentId,
            (spans) => ({ checked, spans }),
            out,
            usedIds,
          );
        }
      }
      return;
    }
    case 'codeBlock': {
      const id = extractId(node, usedIds);
      const code = (node.content ?? [])
        .map((c) => (typeof c.text === 'string' ? c.text : ''))
        .join('');
      const rawLanguage = getStringAttr(node.attrs, 'language').trim();
      const language = rawLanguage;
      const rawCaption = getStringAttr(node.attrs, 'caption').trim();
      const caption = rawCaption.length > 0 ? rawCaption : null;
      const content: CodeContent = caption ? { code, language, caption } : { code, language };
      out.push({ id, parentId, type: 'code', content });
      return;
    }
    case 'horizontalRule': {
      const id = extractId(node, usedIds);
      out.push({ id, parentId, type: 'divider', content: {} });
      return;
    }
    case 'table': {
      const id = extractId(node, usedIds);
      out.push({ id, parentId, type: 'table', content: extractTableContent(node) });
      return;
    }
    case 'imageBlock': {
      const id = extractId(node, usedIds);
      const url = getStringAttr(node.attrs, 'url').trim();
      if (!url) {
        return;
      }
      const rawAlt = getStringAttr(node.attrs, 'alt').trim();
      const rawCaption = getStringAttr(node.attrs, 'caption').trim();
      const content: ImageContent = {
        url,
        ...(rawAlt ? { alt: rawAlt } : {}),
        ...(rawCaption ? { caption: rawCaption } : {}),
      };
      out.push({ id, parentId, type: 'image', content });
      return;
    }
    case 'audioBlock': {
      const id = extractId(node, usedIds);
      const url = getStringAttr(node.attrs, 'url').trim();
      if (!url) {
        return;
      }
      const rawTitle = getStringAttr(node.attrs, 'title').trim();
      const rawSubtitleUrl = getStringAttr(node.attrs, 'subtitleUrl').trim();
      const rawCaption = getStringAttr(node.attrs, 'caption').trim();
      const content: AudioContent = {
        url,
        ...(rawTitle ? { title: rawTitle } : {}),
        ...(rawSubtitleUrl ? { subtitleUrl: rawSubtitleUrl } : {}),
        ...(rawCaption ? { caption: rawCaption } : {}),
      };
      out.push({ id, parentId, type: 'audio', content });
      return;
    }
    case 'mathBlock': {
      const id = extractId(node, usedIds);
      const expression = getStringAttr(node.attrs, 'expression');
      out.push({ id, parentId, type: 'math', content: { expression } });
      return;
    }
    default:
      return;
  }
}

export function docToFlatBlocks(doc: JSONContent): LocalBlock[] {
  const out: LocalBlock[] = [];
  const usedIds = new Set<string>();
  for (const child of doc.content ?? []) {
    walkNode(child, null, out, usedIds);
  }
  return out;
}

function normalizeNativeContent(type: BlockType, content: BlockContent): BlockContent {
  if (type === 'table') {
    const table = content as TableContent;
    if (table.header === null) {
      return { alignments: table.alignments, rows: table.rows };
    }
  }
  return content;
}

export function docToNativeDocument(doc: JSONContent): NativeDocumentPayload {
  return flatBlocksToNativeDocument(docToFlatBlocks(doc));
}

function flatBlocksToNativeDocument(flat: LocalBlock[]): NativeDocumentPayload {
  const childrenByParent = new Map<string | null, LocalBlock[]>();
  for (const block of flat) {
    const bucket = childrenByParent.get(block.parentId);
    if (bucket) {
      bucket.push(block);
    } else {
      childrenByParent.set(block.parentId, [block]);
    }
  }

  const buildNodes = (parentId: string | null): NativeDocumentNode[] =>
    (childrenByParent.get(parentId) ?? []).map((block) => ({
      type: block.type,
      content: normalizeNativeContent(block.type, block.content),
      children: buildNodes(block.id),
    }));

  return {
    schemaVersion: 1,
    blocks: buildNodes(null),
  };
}

function draftContent(doc: JSONContent, schema?: Schema): string {
  const node = schema?.nodeFromJSON(doc);
  node?.check();
  return JSON.stringify(node?.toJSON() ?? doc, (key, value: unknown) => {
    if (key !== 'attrs' || !value || typeof value !== 'object') return value;
    const attrs = Object.entries(value).filter(([name]) => name !== 'blockId');
    return attrs.length ? Object.fromEntries(attrs) : undefined;
  });
}

function canRoundTripDraft(doc: JSONContent, flat: LocalBlock[], schema?: Schema): boolean {
  const restored = blocksToDoc(
    flat.map(({ id, parentId, type, content }) => ({
      id,
      parentBlockId: parentId,
      type,
      content,
      version: 1,
    })),
  );
  return draftContent(doc, schema) === draftContent(restored, schema);
}

export function serializeDraftForDownload(
  rawContent: string | undefined,
  liveDoc?: JSONContent | null,
  schema?: Schema,
): { content: string; extension: 'sharpnote' | 'json' } | null {
  const source = liveDoc ? JSON.stringify(liveDoc) : rawContent;
  if (source === undefined) return null;
  const fallback = { content: source, extension: 'json' } as const;

  try {
    const parsed: unknown = liveDoc ?? JSON.parse(source);
    if (!parsed || typeof parsed !== 'object') return fallback;
    const record = parsed as Record<string, unknown>;
    if (record['schemaVersion'] === 1 && Array.isArray(record['blocks'])) {
      return { content: source, extension: 'sharpnote' };
    }
    if (record['type'] !== 'doc' || !Array.isArray(record['content'])) return fallback;

    const flat = docToFlatBlocks(record);
    if (!canRoundTripDraft(record, flat, schema)) return fallback;
    return {
      content: JSON.stringify(flatBlocksToNativeDocument(flat), null, 2),
      extension: 'sharpnote',
    };
  } catch {
    return fallback;
  }
}

export function extractOutlineFromDoc(doc: JSONContent): OutlineItem[] {
  const items: OutlineItem[] = [];
  const walk = (node: JSONContent) => {
    if (node.type === 'heading') {
      const text = spansToPlainText(inlineNodesToSpans(node.content)).trim();
      if (text) {
        const blockId = getStringAttr(node.attrs, 'blockId');
        items.push({
          id: blockId || `h-${items.length}`,
          level: clampHeadingLevel(getAttr(node.attrs, 'level')),
          text,
        });
      }
    }
    for (const child of node.content ?? []) {
      walk(child);
    }
  };
  walk(doc);
  return items;
}
