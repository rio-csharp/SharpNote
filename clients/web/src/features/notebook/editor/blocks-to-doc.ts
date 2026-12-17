import type { JSONContent } from '@tiptap/react';
import type {
  AudioContent,
  BlockResponse,
  BlockSpan,
  BulletedListContent,
  CalloutContent,
  CodeContent,
  FootnoteContent,
  HeadingContent,
  ImageContent,
  MathContent,
  NumberedListContent,
  ParagraphContent,
  QuoteContent,
  TableColumnAlignment,
  TableContent,
  TodoContent,
  ToggleContent,
} from '@core/blocks/block-api';
import {
  clampHeadingLevel,
  normalizeAlignment,
  normalizeCalloutVariant,
  spansToInlineNodes,
} from './span-adapter';

function compareSortKeys(a: BlockResponse, b: BlockResponse): number {
  if (a.sortKey < b.sortKey) return -1;
  if (a.sortKey > b.sortKey) return 1;
  if (a.id < b.id) return -1;
  if (a.id > b.id) return 1;
  return 0;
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
  if (
    !requireLeadingParagraph &&
    spans.length === 0 &&
    firstChild &&
    firstChild.type !== 'paragraph'
  ) {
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
    case 'audio': {
      const c = block.content as AudioContent;
      return {
        type: 'audioBlock',
        attrs: {
          blockId: block.id,
          url: c.url ?? '',
          title: c.title ?? null,
          subtitleUrl: c.subtitleUrl ?? null,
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
