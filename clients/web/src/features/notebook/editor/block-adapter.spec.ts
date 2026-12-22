import { describe, expect, it } from 'vitest';
import type { BlockResponse, BlockType, BlockContent } from '@core/blocks/block-api';
import {
  blocksToDoc,
  docToFlatBlocks,
  extractOutlineFromDoc,
  isGuid,
  type LocalBlock,
} from './block-adapter';
import { diffBlocksToOps } from './block-diff';

function makeBlock(
  id: string,
  type: BlockType,
  content: BlockContent,
  options?: { parentBlockId?: string | null; version?: number },
): BlockResponse {
  return {
    id,
    parentBlockId: options?.parentBlockId ?? null,
    type,
    content,
    version: options?.version ?? 1,
  };
}

describe('block-adapter round-trip', () => {
  it('preserves all 14 block types and all 13 inline marks with zero diff', () => {
    const blocks: BlockResponse[] = [
      makeBlock('00000000-0000-0000-0000-000000000001', 'heading', {
        level: 1,
        spans: [{ text: 'Title', marks: [] }],
      }),
      makeBlock('00000000-0000-0000-0000-000000000002', 'paragraph', {
        spans: [
          { text: 'Bold', marks: [{ kind: 'bold' }] },
          { text: ' ' },
          { text: 'Italic', marks: [{ kind: 'italic' }] },
          { text: 'Underline', marks: [{ kind: 'underline' }] },
          { text: 'Strike', marks: [{ kind: 'strike' }] },
          { text: 'Code', marks: [{ kind: 'code' }] },
          { text: 'Ctrl+K', marks: [{ kind: 'kbd' }] },
          { text: '2', marks: [{ kind: 'sup' }] },
          { text: 'n', marks: [{ kind: 'sub' }] },
          { text: 'x^2', marks: [{ kind: 'math' }] },
          { text: 'Link', marks: [{ kind: 'link', href: 'https://example.com' }] },
          { text: 'Colored', marks: [{ kind: 'color', name: 'info' }] },
          { text: 'Highlight', marks: [{ kind: 'highlight', name: 'warning' }] },
          { text: '1', marks: [{ kind: 'footnoteRef', id: 'fn1' }] },
          { text: 'line1\nline2', marks: null },
        ],
      }),
      makeBlock('00000000-0000-0000-0000-000000000003', 'quote', {
        spans: [{ text: 'Quoted text' }],
      }),
      makeBlock('00000000-0000-0000-0000-000000000004', 'callout', {
        variant: 'tip',
        spans: [{ text: 'Helpful tip' }],
      }),
      makeBlock('00000000-0000-0000-0000-000000000005', 'toggle', {
        spans: [{ text: 'Details' }],
      }),
      makeBlock(
        '00000000-0000-0000-0000-000000000006',
        'paragraph',
        { spans: [{ text: 'Inside toggle' }] },
        { parentBlockId: '00000000-0000-0000-0000-000000000005' },
      ),
      makeBlock('00000000-0000-0000-0000-000000000007', 'bulleted-list', {
        spans: [{ text: 'Bullet 1' }],
      }),
      makeBlock('00000000-0000-0000-0000-000000000008', 'numbered-list', {
        spans: [{ text: 'Step 3' }],
        start: 3,
      }),
      makeBlock('00000000-0000-0000-0000-000000000009', 'todo', {
        checked: true,
        spans: [{ text: 'Done task' }],
      }),
      makeBlock('00000000-0000-0000-0000-000000000010', 'code', {
        code: 'const x = 1;',
        language: 'ts',
        caption: 'Example',
      }),
      makeBlock('00000000-0000-0000-0000-000000000011', 'divider', {}),
      makeBlock('00000000-0000-0000-0000-000000000012', 'table', {
        alignments: ['left', 'center', 'right'],
        header: [[{ text: 'A' }], [{ text: 'B' }], [{ text: 'C' }]],
        rows: [[[{ text: '1' }], [{ text: '2' }], [{ text: '3' }]]],
      }),
      makeBlock('00000000-0000-0000-0000-000000000013', 'image', {
        url: 'https://example.com/pic.png',
        alt: 'Pic',
        caption: 'A picture',
      }),
      makeBlock('00000000-0000-0000-0000-000000000014', 'math', {
        expression: 'E = mc^2',
      }),
      makeBlock('00000000-0000-0000-0000-000000000015', 'footnote', {
        identifier: 'fn1',
        spans: [{ text: 'Footnote body' }],
      }),
    ];

    const doc = blocksToDoc(blocks);
    const flat = docToFlatBlocks(doc);
    const ops = diffBlocksToOps(blocks, flat);

    expect(flat).toHaveLength(blocks.length);
    expect(ops).toEqual([]);
  });

  it('extracts outline headings in server-returned order', () => {
    const doc = blocksToDoc([
      makeBlock('h1', 'heading', { level: 1, spans: [{ text: 'Intro' }] }),
      makeBlock('p1', 'paragraph', { spans: [{ text: 'Body' }] }),
      makeBlock('h2', 'heading', { level: 2, spans: [{ text: 'Details' }] }),
    ]);

    expect(extractOutlineFromDoc(doc)).toEqual([
      { id: 'h1', level: 1, text: 'Intro' },
      { id: 'h2', level: 2, text: 'Details' },
    ]);
  });

  it('handles tables with omitted header as no header row', () => {
    const table = makeBlock('00000000-0000-0000-0000-000000000021', 'table', {
      alignments: ['none', 'left'],
      rows: [[[{ text: 'A' }], [{ text: 'B' }]]],
    });
    const doc = blocksToDoc([table]);
    const flat = docToFlatBlocks(doc);
    expect(diffBlocksToOps([table], flat)).toEqual([]);
  });
});

describe('diffBlocksToOps', () => {
  it('moves a surviving child out of a deleted parent before deleting the parent', () => {
    const parentId = '00000000-0000-0000-0000-000000000001';
    const childId = '00000000-0000-0000-0000-000000000002';
    const baseline = [
      makeBlock(parentId, 'quote', { spans: [{ text: 'Quote' }] }, { version: 1 }),
      makeBlock(childId, 'paragraph', { spans: [{ text: 'Child' }] }, { parentBlockId: parentId, version: 3 }),
    ];

    const current: LocalBlock[] = [
      { id: childId, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Child' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'move', blockId: childId, parentBlockId: null, afterBlockId: null, baseVersion: 3 },
      { op: 'delete', blockId: parentId, baseVersion: 1 },
    ]);
  });

  it('does not emit redundant moves when deleting the first root block', () => {
    const b1 = '00000000-0000-0000-0000-000000000001';
    const b2 = '00000000-0000-0000-0000-000000000002';
    const baseline = [
      makeBlock(b1, 'paragraph', { spans: [{ text: 'First' }] }),
      makeBlock(b2, 'paragraph', { spans: [{ text: 'Second' }] }),
    ];

    const current: LocalBlock[] = [
      { id: b2, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Second' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([{ op: 'delete', blockId: b1, baseVersion: 1 }]);
  });

  it('defers container-to-leaf type change until after children are removed or moved', () => {
    const parentId = '00000000-0000-0000-0000-000000000001';
    const childId = '00000000-0000-0000-0000-000000000002';
    const baseline = [
      makeBlock(parentId, 'quote', { spans: [{ text: 'Quote' }] }, { version: 2 }),
      makeBlock(childId, 'paragraph', { spans: [{ text: 'Child' }] }, { parentBlockId: parentId, version: 1 }),
    ];

    const current: LocalBlock[] = [
      { id: parentId, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Quote' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops.map((o) => `${o.op}:${o.blockId}`)).toEqual([
      `delete:${childId}`,
      `update:${parentId}`,
    ]);
    expect(ops[1]).toMatchObject({ op: 'update', blockId: parentId, type: 'paragraph', baseVersion: 2 });
  });

  it('replaces GUID tempIds with non-GUID tempIds and emits afterBlockId null on insert', () => {
    const fakeGuid = '11111111-1111-1111-1111-111111111111';
    const current: LocalBlock[] = [
      { id: fakeGuid, parentId: null, type: 'paragraph', content: { spans: [{ text: 'New' }] } },
    ];

    const ops = diffBlocksToOps([], current);
    expect(ops).toHaveLength(1);
    const firstOp = ops[0];
    expect(firstOp?.op).toBe('insert');
    expect(firstOp?.tempId).toBeTruthy();
    expect(isGuid(firstOp?.tempId ?? '')).toBe(false);
    expect(firstOp?.parentBlockId).toBeNull();
    expect(firstOp?.afterBlockId).toBeNull();
  });

  it('treats a single empty paragraph on an empty page as no changes', () => {
    const emptyDoc = blocksToDoc([]);
    const flat = docToFlatBlocks(emptyDoc);
    expect(diffBlocksToOps([], flat)).toEqual([]);
  });

  it('deletes saved blocks when clearing a non-empty page down to a single empty paragraph', () => {
    const b1 = '00000000-0000-0000-0000-000000000001';
    const b2 = '00000000-0000-0000-0000-000000000002';
    const baseline = [
      makeBlock(b1, 'paragraph', { spans: [{ text: 'Hello' }] }, { version: 2 }),
      makeBlock(b2, 'paragraph', { spans: [{ text: 'World' }] }, { version: 1 }),
    ];

    const ops = diffBlocksToOps(baseline, [
      { id: b1, parentId: null, type: 'paragraph', content: { spans: [] } },
    ]);

    expect(ops).toEqual([
      { op: 'delete', blockId: b1, baseVersion: 2 },
      { op: 'delete', blockId: b2, baseVersion: 1 },
    ]);
  });

  it('preserves none table column alignments with zero diff', () => {
    const table = makeBlock('00000000-0000-0000-0000-000000000020', 'table', {
      alignments: ['none', 'none'],
      header: [[{ text: 'Col 1' }], [{ text: 'Col 2' }]],
      rows: [[[{ text: 'A' }], [{ text: 'B' }]]],
    });
    const doc = blocksToDoc([table]);
    const flat = docToFlatBlocks(doc);
    expect(diffBlocksToOps([table], flat)).toEqual([]);
  });

  it('increments baseVersion when a container-to-leaf block is also moved in the same batch', () => {
    const parentId = '00000000-0000-0000-0000-000000000001';
    const childListId = '00000000-0000-0000-0000-000000000002';
    const baseline = [
      makeBlock(parentId, 'bulleted-list', { spans: [{ text: 'Outer' }] }, { version: 1 }),
      makeBlock(childListId, 'bulleted-list', { spans: [{ text: 'Inner' }] }, { parentBlockId: parentId, version: 3 }),
    ];

    const current: LocalBlock[] = [
      { id: parentId, parentId: null, type: 'bulleted-list', content: { spans: [{ text: 'Outer' }] } },
      { id: childListId, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Inner' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'move', blockId: childListId, parentBlockId: null, afterBlockId: parentId, baseVersion: 3 },
      {
        op: 'update',
        blockId: childListId,
        type: 'paragraph',
        content: { spans: [{ text: 'Inner' }] },
        baseVersion: 4,
      },
    ]);
  });

  it('keeps a leading paragraph on empty list items whose first child is a non-paragraph block', () => {
    const listId = '00000000-0000-0000-0000-000000000030';
    const codeId = '00000000-0000-0000-0000-000000000031';
    const doc = blocksToDoc([
      makeBlock(listId, 'bulleted-list', { spans: [] }),
      makeBlock(codeId, 'code', { code: 'hi', language: 'text' }, { parentBlockId: listId }),
    ]);

    const bulletList = doc.content?.[0];
    const listItem = bulletList?.content?.[0];
    expect(listItem?.content?.[0]?.type).toBe('paragraph');
    expect(listItem?.content?.[1]?.type).toBe('codeBlock');
  });

  it('round-trips audio blocks and pronunciation/audio/audioButton marks with zero diff', () => {
    const audioBlock = makeBlock('00000000-0000-0000-0000-000000000040', 'audio', {
      url: '/api/media/11111111-1111-1111-1111-111111111111',
      title: 'Listening 1',
      subtitleUrl: '/api/media/22222222-2222-2222-2222-222222222222',
      caption: 'Unit 1',
    });
    const paraBlock = makeBlock('00000000-0000-0000-0000-000000000041', 'paragraph', {
      spans: [
        { text: 'ephemeral', marks: [{ kind: 'pronunciation' }] },
        { text: ' — ' },
        {
          text: 'Example sentence.',
          marks: [{ kind: 'audio', href: '/api/media/33333333-3333-3333-3333-333333333333' }],
        },
        { text: ' ' },
        {
          text: '🔊',
          marks: [{ kind: 'audioButton', href: '/api/media/44444444-4444-4444-4444-444444444444' }],
        },
      ],
    });

    const doc = blocksToDoc([audioBlock, paraBlock]);
    const flat = docToFlatBlocks(doc);
    expect(diffBlocksToOps([audioBlock, paraBlock], flat)).toEqual([]);
  });
});
