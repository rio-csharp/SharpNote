import type { JSONContent } from '@tiptap/react';
import type {
  BlockMark,
  BlockSpan,
  CalloutVariant,
  PaletteColor,
  TableColumnAlignment,
} from '@core/blocks/block-api';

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

export function getAttr(attrs: Record<string, unknown> | undefined, key: string): unknown {
  return attrs ? attrs[key] : undefined;
}

export function getStringAttr(attrs: Record<string, unknown> | undefined, key: string): string {
  const value = getAttr(attrs, key);
  return typeof value === 'string' ? value : '';
}

export function normalizeCalloutVariant(value: unknown): CalloutVariant {
  return typeof value === 'string' && VALID_CALLOUT_VARIANTS.has(value)
    ? (value as CalloutVariant)
    : 'note';
}

export function normalizeAlignment(value: unknown): TableColumnAlignment {
  return typeof value === 'string' && VALID_ALIGNMENTS.has(value)
    ? (value as TableColumnAlignment)
    : 'none';
}

export function clampHeadingLevel(value: unknown): 1 | 2 | 3 | 4 | 5 | 6 {
  const num = typeof value === 'number' ? Math.round(value) : 1;
  if (num <= 1) return 1;
  if (num >= 6) return 6;
  return num as 1 | 2 | 3 | 4 | 5 | 6;
}

function normalizeColor(value: unknown): PaletteColor | null {
  return typeof value === 'string' && VALID_COLORS.has(value) ? (value as PaletteColor) : null;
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
    case 'pronunciation':
      return { type: 'wordPronunciation' };
    case 'audio':
      return { type: 'audioMark', attrs: { href: mark.href } };
    case 'math':
    case 'audioButton':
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
    case 'wordPronunciation':
      return { kind: 'pronunciation' };
    case 'audioMark': {
      const href = getStringAttr(mark.attrs, 'href').trim();
      return href ? { kind: 'audio', href } : null;
    }
    default:
      return null;
  }
}

function markSortKey(mark: BlockMark): string {
  switch (mark.kind) {
    case 'link':
      return `link:${mark.href}`;
    case 'audio':
      return `audio:${mark.href}`;
    case 'audioButton':
      return `audioButton:${mark.href}`;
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

function canMergeSpans(a: BlockMark[], b: BlockMark[]): boolean {
  if (a.length !== b.length) return false;
  for (let i = 0; i < a.length; i += 1) {
    const left = a[i];
    const right = b[i];
    if (left?.kind === 'math' || left?.kind === 'audioButton') return false;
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

    const marks = span.marks ?? [];
    const tipTapMarks = marks
      .map(markToTipTap)
      .filter((m): m is NonNullable<typeof m> => m !== null);

    const isMath = marks.some((m) => m.kind === 'math');
    const audioBtn = marks.find((m) => m.kind === 'audioButton');
    if (isMath) {
      const node: JSONContent = {
        type: 'inlineMath',
        attrs: {
          expression: span.text,
          ...(audioBtn?.kind === 'audioButton' ? { audioButtonHref: audioBtn.href } : {}),
        },
      };
      if (tipTapMarks.length > 0) {
        node.marks = tipTapMarks;
      }
      nodes.push(node);
      continue;
    }

    if (audioBtn?.kind === 'audioButton') {
      const node: JSONContent = {
        type: 'inlineAudioButton',
        attrs: { href: audioBtn.href, text: span.text },
      };
      if (tipTapMarks.length > 0) {
        node.marks = tipTapMarks;
      }
      nodes.push(node);
      continue;
    }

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
        const hardBreakNode: JSONContent = { type: 'hardBreak' };
        if (tipTapMarks.length > 0) {
          hardBreakNode.marks = tipTapMarks;
        }
        nodes.push(hardBreakNode);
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
    const nodeMarks = (node.marks ?? [])
      .map(tipTapMarkToBlock)
      .filter((m): m is BlockMark => m !== null);

    if (node.type === 'text' && typeof node.text === 'string' && node.text.length > 0) {
      raw.push({ text: node.text, marks: canonicalizeMarks(nodeMarks) });
    } else if (node.type === 'hardBreak') {
      raw.push({ text: '\n', marks: canonicalizeMarks(nodeMarks) });
    } else if (node.type === 'inlineMath') {
      const expression = getStringAttr(node.attrs, 'expression');
      if (expression.length > 0) {
        const audioButtonHref = getStringAttr(node.attrs, 'audioButtonHref').trim();
        const combinedMarks: BlockMark[] = [
          { kind: 'math' },
          ...(audioButtonHref ? [{ kind: 'audioButton' as const, href: audioButtonHref }] : []),
          ...nodeMarks,
        ];
        raw.push({ text: expression, marks: canonicalizeMarks(combinedMarks) });
      }
    } else if (node.type === 'inlineAudioButton') {
      const href = getStringAttr(node.attrs, 'href').trim();
      if (href.length > 0) {
        const text = getStringAttr(node.attrs, 'text') || '🔊';
        raw.push({
          text,
          marks: canonicalizeMarks([{ kind: 'audioButton', href }, ...nodeMarks]),
        });
      }
    }
  }

  const merged: BlockSpan[] = [];
  for (const span of raw) {
    const prev = merged[merged.length - 1];
    if (prev && canMergeSpans(prev.marks ?? [], span.marks ?? [])) {
      prev.text += span.text;
    } else {
      merged.push({ text: span.text, marks: span.marks ?? [] });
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
