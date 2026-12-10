import type { JSONContent } from '@tiptap/react';
import {
  CONTAINER_BLOCK_TYPES,
  type BlockContent,
  type BlockMark,
  type BlockResponse,
  type BlockSpan,
  type BlockType,
  type BulletedListContent,
  type CalloutContent,
  type CalloutVariant,
  type CodeContent,
  type FootnoteContent,
  type HeadingContent,
  type ImageContent,
  type MathContent,
  type NumberedListContent,
  type PaletteColor,
  type ParagraphContent,
  type QuoteContent,
  type TableColumnAlignment,
  type TableContent,
  type TodoContent,
  type ToggleContent,
} from '@core/blocks/block-api';

export interface LocalBlock {
  id: string;
  parentId: string | null;
  type: BlockType;
  content: BlockContent;
}

export interface OutlineItem {
  id: string;
  level: 1 | 2 | 3 | 4 | 5 | 6;
  text: string;
}

const GUID_PATTERN =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

const VALID_COLORS: ReadonlySet<string> = new Set<PaletteColor>([
  'primary',
  'info',
  'success',
  'warning',
  'danger',
  'muted',
]);

const VALID_CALLOUT_VARIANTS: ReadonlySet<string> = new Set<CalloutVariant>([
  'note',
  'tip',
  'important',
  'warning',
  'caution',
]);

const VALID_ALIGNMENTS: ReadonlySet<string> = new Set<TableColumnAlignment>([
  'none',
  'left',
  'center',
  'right',
]);

let tempCounter = 0;

export function createTempBlockId(): string {
  tempCounter += 1;
  return `tmp-${Date.now().toString(36)}-${tempCounter.toString(36)}`;
}

export function isGuid(value: string): boolean {
  return GUID_PATTERN.test(value);
}

function getAttr(attrs: Record<string, unknown> | undefined, key: string): unknown {
  return attrs ? attrs[key] : undefined;
}

function getStringAttr(attrs: Record<string, unknown> | undefined, key: string): string {
  const value = getAttr(attrs, key);
  return typeof value === 'string' ? value : '';
}

function compareSortKeys(a: BlockResponse, b: BlockResponse): number {
  if (a.sortKey < b.sortKey) return -1;
  if (a.sortKey > b.sortKey) return 1;
  if (a.id < b.id) return -1;
  if (a.id > b.id) return 1;
  return 0;
}

function normalizeColor(value: unknown): PaletteColor | null {
  return typeof value === 'string' && VALID_COLORS.has(value) ? (value as PaletteColor) : null;
}

function normalizeCalloutVariant(value: unknown): CalloutVariant {
  return typeof value === 'string' && VALID_CALLOUT_VARIANTS.has(value)
    ? (value as CalloutVariant)
    : 'note';
}

function normalizeAlignment(value: unknown): TableColumnAlignment {
  return typeof value === 'string' && VALID_ALIGNMENTS.has(value)
    ? (value as TableColumnAlignment)
    : 'none';
}

function clampHeadingLevel(value: unknown): 1 | 2 | 3 | 4 | 5 | 6 {
  const num = typeof value === 'number' ? Math.round(value) : 1;
  if (num <= 1) return 1;
  if (num >= 6) return 6;
  return num as 1 | 2 | 3 | 4 | 5 | 6;
}

function markToTipTap(mark: BlockMark): NonNullable<JSONContent['marks']>[number] | null {
  switch (mark.kind) {
    case 'bold':
      return { type: 'bold' };
    case 'italic':
      return { type: 'italic' };
    case 'underline':
      return { type: 'underline' };
    case 'strike':
      return { type: 'strike' };
    case 'code':
      return { type: 'code' };
    case 'kbd':
      return { type: 'kbd' };
    case 'sup':
      return { type: 'superscript' };
    case 'sub':
      return { type: 'subscript' };
    case 'link':
      return { type: 'link', attrs: { href: mark.href } };
    case 'color':
      return { type: 'textColor', attrs: { name: mark.name } };
    case 'highlight':
      return { type: 'textHighlight', attrs: { name: mark.name } };
    case 'footnoteRef':
      return { type: 'footnoteRef', attrs: { id: mark.id } };
    case 'math':
      return null;
  }
}

function tipTapMarkToBlock(mark: {
  type: string;
  attrs?: Record<string, unknown>;
}): BlockMark | null {
  switch (mark.type) {
    case 'bold':
      return { kind: 'bold' };
    case 'italic':
      return { kind: 'italic' };
    case 'underline':
      return { kind: 'underline' };
    case 'strike':
      return { kind: 'strike' };
    case 'code':
      return { kind: 'code' };
    case 'kbd':
      return { kind: 'kbd' };
    case 'superscript':
      return { kind: 'sup' };
    case 'subscript':
      return { kind: 'sub' };
    case 'link': {
      const href = getStringAttr(mark.attrs, 'href').trim();
      return href ? { kind: 'link', href } : null;
    }
    case 'textColor': {
      const name = normalizeColor(getAttr(mark.attrs, 'name'));
      return name ? { kind: 'color', name } : null;
    }
    case 'textHighlight': {
      const name = normalizeColor(getAttr(mark.attrs, 'name'));
      return name ? { kind: 'highlight', name } : null;
    }
    case 'footnoteRef': {
      const id = getStringAttr(mark.attrs, 'id').trim();
      return id ? { kind: 'footnoteRef', id } : null;
    }
    default:
      return null;
  }
}

function markSortKey(mark: BlockMark): string {
  switch (mark.kind) {
    case 'link':
      return `link:${mark.href}`;
    case 'color':
      return `color:${mark.name}`;
    case 'highlight':
      return `highlight:${mark.name}`;
    case 'footnoteRef':
      return `footnoteRef:${mark.id}`;
    default:
      return mark.kind;
  }
}

function canonicalizeMarks(marks: BlockMark[]): BlockMark[] {
  const seen = new Map<string, BlockMark>();
  for (const mark of marks) {
    seen.set(markSortKey(mark), mark);
  }
  return Array.from(seen.entries())
    .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0))
    .map(([, m]) => m);
}

function marksEqual(a: BlockMark[], b: BlockMark[]): boolean {
  if (a.length !== b.length) return false;
  for (let i = 0; i < a.length; i += 1) {
    const left = a[i];
    const right = b[i];
    if (!left || !right || markSortKey(left) !== markSortKey(right)) {
      return false;
    }
  }
  return true;
}

export function spansToInlineNodes(spans: readonly BlockSpan[] | undefined): JSONContent[] {
  if (!spans || spans.length === 0) {
    return [];
  }

  const nodes: JSONContent[] = [];

  for (const span of spans) {
    if (!span.text) {
      continue;
    }

    const isMath = span.marks.some((m) => m.kind === 'math');
    if (isMath) {
      nodes.push({
        type: 'inlineMath',
        attrs: { expression: span.text },
      });
      continue;
    }

    const tipTapMarks = span.marks
      .map(markToTipTap)
      .filter((m): m is NonNullable<typeof m> => m !== null);

    const parts = span.text.split('\n');
    for (let i = 0; i < parts.length; i += 1) {
      const segment = parts[i] ?? '';
      if (segment.length > 0) {
        const node: JSONContent = { type: 'text', text: segment };
        if (tipTapMarks.length > 0) {
          node.marks = tipTapMarks;
        }
        nodes.push(node);
      }
      if (i < parts.length - 1) {
        nodes.push({ type: 'hardBreak' });
      }
    }
  }

  return nodes;
}

export function inlineNodesToSpans(nodes: readonly JSONContent[] | undefined): BlockSpan[] {
  if (!nodes || nodes.length === 0) {
    return [];
  }

  const raw: BlockSpan[] = [];

  for (const node of nodes) {
    if (node.type === 'text' && typeof node.text === 'string' && node.text.length > 0) {
      const marks = canonicalizeMarks(
        (node.marks ?? [])
          .map(tipTapMarkToBlock)
          .filter((m): m is BlockMark => m !== null),
      );
      raw.push({ text: node.text, marks });
    } else if (node.type === 'hardBreak') {
      raw.push({ text: '\n', marks: [] });
    } else if (node.type === 'inlineMath') {
      const expression = getStringAttr(node.attrs, 'expression');
      if (expression.length > 0) {
        raw.push({ text: expression, marks: [{ kind: 'math' }] });
      }
    }
  }

  const merged: BlockSpan[] = [];
  for (const span of raw) {
    const prev = merged[merged.length - 1];
    if (prev && marksEqual(prev.marks, span.marks)) {
      prev.text += span.text;
    } else {
      merged.push({ text: span.text, marks: span.marks });
    }
  }

  return merged;
}

export function spansToPlainText(spans: readonly BlockSpan[] | undefined): string {
  if (!spans || spans.length === 0) {
    return '';
  }
  return spans.map((s) => s.text).join('');
}

function paragraphNode(spans: readonly BlockSpan[], blockId?: string): JSONContent {
  const inline = spansToInlineNodes(spans);
  const node: JSONContent = {
    type: 'paragraph',
    ...(blockId ? { attrs: { blockId } } : {}),
  };
  if (inline.length > 0) {
    node.content = inline;
  }
  return node;
}

function buildContainerChildren(
  spans: readonly BlockSpan[],
  children: readonly BlockResponse[],
  childrenByParent: Map<string | null, BlockResponse[]>,
  requireLeadingParagraph = false,
): JSONContent[] {
  const childNodes = buildSiblingNodes(children, childrenByParent);
  const firstChild = childNodes[0];
  if (!requireLeadingParagraph && spans.length === 0 && firstChild && firstChild.type !== 'paragraph') {
    return childNodes;
  }
  return [paragraphNode(spans), ...childNodes];
}

function tableToNode(block: BlockResponse): JSONContent {
  const content = block.content as TableContent;
  const colCount = Math.max(
    content.alignments?.length ?? 0,
    content.header?.length ?? 0,
    ...(content.rows ?? []).map((r) => r.length),
    1,
  );
  const alignments: TableColumnAlignment[] = Array.from({ length: colCount }, (_, i) =>
    normalizeAlignment(content.alignments?.[i]),
  );

  const rows: JSONContent[] = [];

  if (content.header && content.header.length > 0) {
    rows.push({
      type: 'tableRow',
      content: Array.from({ length: colCount }, (_, i) => ({
        type: 'tableHeader',
        attrs: { align: alignments[i] ?? 'none' },
        content: [paragraphNode(content.header?.[i] ?? [])],
      })),
    });
  }

  for (const row of content.rows ?? []) {
    rows.push({
      type: 'tableRow',
      content: Array.from({ length: colCount }, (_, i) => ({
        type: 'tableCell',
        attrs: { align: alignments[i] ?? 'none' },
        content: [paragraphNode(row[i] ?? [])],
      })),
    });
  }

  if (rows.length === 0) {
    rows.push({
      type: 'tableRow',
      content: alignments.map((align) => ({
        type: 'tableCell',
        attrs: { align },
        content: [paragraphNode([])],
      })),
    });
  }

  return {
    type: 'table',
    attrs: { blockId: block.id },
    content: rows,
  };
}

function buildSingleBlockNode(
  block: BlockResponse,
  childrenByParent: Map<string | null, BlockResponse[]>,
): JSONContent {
  const children = childrenByParent.get(block.id) ?? [];

  switch (block.type) {
    case 'paragraph': {
      const c = block.content as ParagraphContent;
      return paragraphNode(c.spans ?? [], block.id);
    }
    case 'heading': {
      const c = block.content as HeadingContent;
      const inline = spansToInlineNodes(c.spans);
      return {
        type: 'heading',
        attrs: { blockId: block.id, level: clampHeadingLevel(c.level) },
        ...(inline.length > 0 ? { content: inline } : {}),
      };
    }
    case 'quote': {
      const c = block.content as QuoteContent;
      return {
        type: 'blockquote',
        attrs: { blockId: block.id },
        content: buildContainerChildren(c.spans ?? [], children, childrenByParent),
      };
    }
    case 'callout': {
      const c = block.content as CalloutContent;
      return {
        type: 'callout',
        attrs: { blockId: block.id, variant: normalizeCalloutVariant(c.variant) },
        content: buildContainerChildren(c.spans ?? [], children, childrenByParent),
      };
    }
    case 'toggle': {
      const c = block.content as ToggleContent;
      const summaryInline = spansToInlineNodes(c.spans);
      const summaryNode: JSONContent = {
        type: 'toggleSummary',
        ...(summaryInline.length > 0 ? { content: summaryInline } : {}),
      };
      const childNodes = buildSiblingNodes(children, childrenByParent);
      return {
        type: 'toggleBlock',
        attrs: { blockId: block.id },
        content: [summaryNode, ...childNodes],
      };
    }
    case 'code': {
      const c = block.content as CodeContent;
      return {
        type: 'codeBlock',
        attrs: {
          blockId: block.id,
          language: c.language || 'text',
          caption: c.caption ?? null,
        },
        ...(c.code ? { content: [{ type: 'text', text: c.code }] } : {}),
      };
    }
    case 'divider':
      return {
        type: 'horizontalRule',
        attrs: { blockId: block.id },
      };
    case 'table':
      return tableToNode(block);
    case 'image': {
      const c = block.content as ImageContent;
      return {
        type: 'imageBlock',
        attrs: {
          blockId: block.id,
          url: c.url ?? '',
          alt: c.alt ?? null,
          caption: c.caption ?? null,
        },
      };
    }
    case 'math': {
      const c = block.content as MathContent;
      return {
        type: 'mathBlock',
        attrs: {
          blockId: block.id,
          expression: c.expression ?? '',
        },
      };
    }
    case 'footnote': {
      const c = block.content as FootnoteContent;
      return {
        type: 'footnoteBlock',
        attrs: {
          blockId: block.id,
          identifier: c.identifier ?? '1',
        },
        content: buildContainerChildren(c.spans ?? [], children, childrenByParent),
      };
    }
    case 'bulleted-list':
    case 'numbered-list':
    case 'todo':
      return paragraphNode([], block.id);
  }
}

function buildSiblingNodes(
  siblings: readonly BlockResponse[],
  childrenByParent: Map<string | null, BlockResponse[]>,
): JSONContent[] {
  const result: JSONContent[] = [];
  let index = 0;

  while (index < siblings.length) {
    const block = siblings[index];
    if (!block) {
      index += 1;
      continue;
    }

    if (block.type === 'bulleted-list') {
      const items: JSONContent[] = [];
      while (index < siblings.length) {
        const item = siblings[index];
        if (item?.type !== 'bulleted-list') break;
        const c = item.content as BulletedListContent;
        items.push({
          type: 'listItem',
          attrs: { blockId: item.id },
          content: buildContainerChildren(
            c.spans ?? [],
            childrenByParent.get(item.id) ?? [],
            childrenByParent,
            true,
          ),
        });
        index += 1;
      }
      result.push({ type: 'bulletList', content: items });
      continue;
    }

    if (block.type === 'numbered-list') {
      const firstContent = block.content as NumberedListContent;
      const listStart = firstContent.start ?? 1;
      const items: JSONContent[] = [];
      while (index < siblings.length) {
        const item = siblings[index];
        if (item?.type !== 'numbered-list') break;
        const c = item.content as NumberedListContent;
        if (items.length > 0 && c.start !== null && c.start !== undefined) {
          break;
        }
        items.push({
          type: 'listItem',
          attrs: { blockId: item.id, start: c.start ?? null },
          content: buildContainerChildren(
            c.spans ?? [],
            childrenByParent.get(item.id) ?? [],
            childrenByParent,
            true,
          ),
        });
        index += 1;
      }
      result.push({
        type: 'orderedList',
        attrs: { start: listStart },
        content: items,
      });
      continue;
    }

    if (block.type === 'todo') {
      const items: JSONContent[] = [];
      while (index < siblings.length) {
        const item = siblings[index];
        if (item?.type !== 'todo') break;
        const c = item.content as TodoContent;
        items.push({
          type: 'taskItem',
          attrs: { blockId: item.id, checked: Boolean(c.checked) },
          content: buildContainerChildren(
            c.spans ?? [],
            childrenByParent.get(item.id) ?? [],
            childrenByParent,
            true,
          ),
        });
        index += 1;
      }
      result.push({ type: 'taskList', content: items });
      continue;
    }

    result.push(buildSingleBlockNode(block, childrenByParent));
    index += 1;
  }

  return result;
}

export function blocksToDoc(blocks: readonly BlockResponse[]): JSONContent {
  const childrenByParent = new Map<string | null, BlockResponse[]>();
  const existingIds = new Set(blocks.map((b) => b.id));

  for (const block of blocks) {
    const parentId =
      block.parentBlockId !== null && existingIds.has(block.parentBlockId)
        ? block.parentBlockId
        : null;
    const list = childrenByParent.get(parentId);
    if (list) {
      list.push(block);
    } else {
      childrenByParent.set(parentId, [block]);
    }
  }

  for (const list of childrenByParent.values()) {
    list.sort(compareSortKeys);
  }

  const rootNodes = buildSiblingNodes(childrenByParent.get(null) ?? [], childrenByParent);
  return {
    type: 'doc',
    content: rootNodes.length > 0 ? rootNodes : [{ type: 'paragraph' }],
  };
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
      const language = rawLanguage.length > 0 ? rawLanguage : 'text';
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

export function extractOutlineFromBlocks(blocks: readonly BlockResponse[]): OutlineItem[] {
  const doc = blocksToDoc(blocks);
  return extractOutlineFromDoc(doc);
}
