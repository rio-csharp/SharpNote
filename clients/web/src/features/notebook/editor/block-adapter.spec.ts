import { Editor } from '@tiptap/react';
import { describe, expect, it } from 'vitest';
import type { BlockOpRequest, BlockResponse, BlockType, BlockContent } from '@core/blocks/block-api';
import {
  blocksToDoc,
  docToFlatBlocks,
  extractOutlineFromDoc,
  isGuid,
  serializeDraftForDownload,
  type LocalBlock,
} from './block-adapter';
import { diffBlocksToOps, hasBlockChanges } from './block-diff';
import { createEditorExtensions } from './create-extensions';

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
  it('retains explicit numbering restarts without copying them to split items', () => {
    const blocks = [
      makeBlock(crypto.randomUUID(), 'numbered-list', { spans: [{ text: 'First' }] }),
      makeBlock(crypto.randomUUID(), 'numbered-list', { spans: [{ text: 'Restart' }], start: 1 }),
    ];
    const editor = new Editor({
      extensions: createEditorExtensions({
        getPlaceholder: () => '',
        getExpandLabel: () => '',
        getCollapseLabel: () => '',
      }),
      content: blocksToDoc(blocks),
    });
    try {
      expect(diffBlocksToOps(blocks, docToFlatBlocks(editor.getJSON()))).toEqual([]);
      editor.commands.setTextSelection(editor.state.doc.content.size);
      expect(editor.commands.splitListItem('listItem')).toBe(true);
      const flat = docToFlatBlocks(editor.getJSON());
      expect(flat[1]?.content).toMatchObject({ start: 1 });
      expect(flat[2]?.type).toBe('numbered-list');
      expect(flat[2]?.content).not.toHaveProperty('start');
    } finally {
      editor.destroy();
    }
  });

  it('preserves adjacent inline formulas and audio buttons as separate nodes', () => {
    const audio = { kind: 'audioButton', href: '/api/media/example' } as const;
    const block = makeBlock(crypto.randomUUID(), 'paragraph', {
      spans: [
        { text: 'x^2', marks: [{ kind: 'math' }] },
        { text: '3', marks: [{ kind: 'math' }] },
        { text: 'Play', marks: [audio] },
        { text: 'Play', marks: [audio] },
      ],
    });
    const flat = docToFlatBlocks(blocksToDoc([block]));
    expect(diffBlocksToOps([block], flat)).toEqual([]);
  });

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

  it('keeps the exact saved JSON if conversion would drop an unknown block or mark', () => {
    const text = { type: 'text', text: 'Keep this text' };
    for (const block of [
      { type: 'oldBlock', content: [text] },
      { type: 'paragraph', content: [{ ...text, marks: [{ type: 'oldMark' }] }] },
      { type: 'blockquote', content: [{ type: 'oldBlock', content: [text] }] },
    ]) {
      const raw = JSON.stringify({ type: 'doc', content: [{ type: 'paragraph' }, block] }, null, 2);
      expect(serializeDraftForDownload(raw)).toEqual({ content: raw, extension: 'json' });
    }
  });

  it('keeps unfinished media from the live editor instead of downloading an older draft', () => {
    const editor = new Editor({
      extensions: createEditorExtensions({
        getPlaceholder: () => '',
        getExpandLabel: () => '',
        getCollapseLabel: () => '',
      }),
      content: {
        type: 'doc',
        content: [{ type: 'imageBlock', attrs: { url: '', caption: 'Work in progress' } }],
      },
    });
    try {
      const doc = editor.getJSON();
      const result = serializeDraftForDownload('{}', doc, editor.schema);
      expect(result?.extension).toBe('json');
      expect(JSON.parse(result!.content)).toEqual(doc);
    } finally {
      editor.destroy();
    }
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

  it('preserves custom audioButton text, combined inline marks, styled line breaks, and empty code language with zero diff', () => {
    const blocks: BlockResponse[] = [
      makeBlock('00000000-0000-0000-0000-000000000042', 'paragraph', {
        spans: [
          {
            text: 'Listen',
            marks: [
              { kind: 'audioButton', href: '/api/media/44444444-4444-4444-4444-444444444444' },
              { kind: 'bold' },
              { kind: 'color', name: 'primary' },
            ],
          },
          { text: ' ' },
          {
            text: 'E = mc^2',
            marks: [{ kind: 'highlight', name: 'warning' }, { kind: 'italic' }, { kind: 'math' }],
          },
          { text: ' ' },
          {
            text: 'x',
            marks: [
              { kind: 'audioButton', href: '/api/media/55555555-5555-5555-5555-555555555555' },
              { kind: 'math' },
            ],
          },
          { text: ' ' },
          {
            text: 'line1\nline2',
            marks: [{ kind: 'bold' }],
          },
        ],
      }),
      makeBlock('00000000-0000-0000-0000-000000000043', 'code', {
        code: 'plain text',
        language: '',
        caption: 'No language',
      }),
    ];

    const doc = blocksToDoc(blocks);
    const flat = docToFlatBlocks(doc);
    expect(diffBlocksToOps(blocks, flat)).toEqual([]);
  });

  it('emits only 1 move op when moving the first block to the end of a large document', () => {
    const count = 600;
    const baseline: BlockResponse[] = Array.from({ length: count }, (_, i) =>
      makeBlock(`00000000-0000-0000-0000-${String(i + 1).padStart(12, '0')}`, 'paragraph', {
        spans: [{ text: `Paragraph ${i}` }],
      }),
    );

    const reordered: LocalBlock[] = [
      ...baseline.slice(1),
      baseline[0]!,
    ].map((b) => ({ id: b.id, parentId: null, type: b.type, content: b.content }));

    const ops = diffBlocksToOps(baseline, reordered);
    expect(ops).toEqual([
      {
        op: 'move',
        blockId: baseline[0]!.id,
        parentBlockId: null,
        afterBlockId: baseline[count - 1]!.id,
        baseVersion: 1,
      },
    ]);
  });

  it('emits only 1 move op when moving the last block to the beginning', () => {
    const count = 600;
    const baseline: BlockResponse[] = Array.from({ length: count }, (_, i) =>
      makeBlock(`00000000-0000-0000-0000-${String(i + 1).padStart(12, '0')}`, 'paragraph', {
        spans: [{ text: `Paragraph ${i}` }],
      }),
    );

    const reordered: LocalBlock[] = [
      baseline[count - 1]!,
      ...baseline.slice(0, count - 1),
    ].map((b) => ({ id: b.id, parentId: null, type: b.type, content: b.content }));

    const ops = diffBlocksToOps(baseline, reordered);
    expect(ops).toEqual([
      {
        op: 'move',
        blockId: baseline[count - 1]!.id,
        parentBlockId: null,
        afterBlockId: null,
        baseVersion: 1,
      },
    ]);
  });

  it('handles 5,000-block single-paragraph edit with 1 op and zero ops when unchanged', () => {
    const count = 5000;
    const baseline: BlockResponse[] = Array.from({ length: count }, (_, i) =>
      makeBlock(`00000000-0000-0000-0000-${String(i + 1).padStart(12, '0')}`, 'paragraph', {
        spans: [{ text: `Block ${i}` }],
      }),
    );
    const current: LocalBlock[] = baseline.map((b) => ({
      id: b.id,
      parentId: null,
      type: b.type,
      content: b.content,
    }));

    expect(diffBlocksToOps(baseline, current)).toEqual([]);

    current[count - 1] = {
      ...current[count - 1]!,
      content: { spans: [{ text: 'Updated last block' }] },
    };
    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      {
        op: 'update',
        blockId: baseline[count - 1]!.id,
        content: { spans: [{ text: 'Updated last block' }] },
        baseVersion: 1,
      },
    ]);
  });

  it('detaches a deepest descendant before moving its ancestor deeper so max depth is never exceeded', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const bId = id(102);

    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      makeBlock(bId, 'toggle', { spans: [{ text: 'B' }] }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      ...chain.slice(0, 9).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
      { id: bId, parentId: null, type: 'toggle', content: { spans: [{ text: 'B' }] } },
      {
        id: id(10),
        parentId: bId,
        type: 'toggle',
        content: { spans: [{ text: 'X10' }] },
      },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'move', blockId: id(10), parentBlockId: bId, afterBlockId: null, baseVersion: 1 },
      { op: 'move', blockId: id(1), parentBlockId: cId, afterBlockId: null, baseVersion: 1 },
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('detaches a deepest descendant into an existing nested container before moving its ancestor deeper', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const bId = id(102);

    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      makeBlock(bId, 'toggle', { spans: [{ text: 'B' }] }, { parentBlockId: cId }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      { id: bId, parentId: cId, type: 'toggle', content: { spans: [{ text: 'B' }] } },
      { id: id(10), parentId: bId, type: 'toggle', content: { spans: [{ text: 'X10' }] } },
      ...chain.slice(0, 9).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'move', blockId: id(10), parentBlockId: bId, afterBlockId: null, baseVersion: 1 },
      { op: 'move', blockId: id(1), parentBlockId: cId, afterBlockId: bId, baseVersion: 1 },
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('deletes the deepest child before moving its ancestor deeper so max depth is never exceeded', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);

    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      ...chain.slice(0, 9).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'delete', blockId: id(10), baseVersion: 1 },
      { op: 'move', blockId: id(1), parentBlockId: cId, afterBlockId: null, baseVersion: 1 },
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('produces valid intermediate and final tree state for reparenting in a 5,000-block nested document', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const pairs = 2500;
    const baseline: BlockResponse[] = [];
    for (let i = 0; i < pairs; i++) {
      const parentId = id(i * 2 + 1);
      const childId = id(i * 2 + 2);
      baseline.push(makeBlock(parentId, 'toggle', { spans: [{ text: `P${i}` }] }));
      baseline.push(
        makeBlock(childId, 'paragraph', { spans: [{ text: `C${i}` }] }, { parentBlockId: parentId }),
      );
    }

    const current: LocalBlock[] = baseline.map((b) => ({
      id: b.id,
      parentId: b.parentBlockId,
      type: b.type,
      content: b.content,
    }));
    // Move the child of parent 0 under parent 2499
    const movedChild = current.splice(1, 1)[0]!;
    movedChild.parentId = id((pairs - 1) * 2 + 1);
    current.push(movedChild);

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      {
        op: 'move',
        blockId: movedChild.id,
        parentBlockId: id((pairs - 1) * 2 + 1),
        afterBlockId: id((pairs - 1) * 2 + 2),
        baseVersion: 1,
      },
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('inserts a new nested container, detaches a deepest descendant into it, then moves the ancestor deeper', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const newBId = 'tmp-new-b';

    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      { id: newBId, parentId: cId, type: 'toggle', content: { spans: [{ text: 'B' }] } },
      { id: id(10), parentId: newBId, type: 'toggle', content: { spans: [{ text: 'X10' }] } },
      ...chain.slice(0, 9).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops.map((o) => `${o.op}:${o.op === 'insert' ? o.tempId : o.blockId}`)).toEqual([
      `insert:${newBId}`,
      `move:${id(10)}`,
      `move:${id(1)}`,
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('emits only 2 ops when deleting a 500-child container while keeping 1 surviving child', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const containerId = id(1);
    const keepId = id(2);
    const baseline: BlockResponse[] = [
      makeBlock(containerId, 'toggle', { spans: [{ text: 'Container' }] }),
      makeBlock(keepId, 'paragraph', { spans: [{ text: 'Keep me' }] }, { parentBlockId: containerId }),
      ...Array.from({ length: 499 }, (_, i) =>
        makeBlock(
          id(i + 3),
          'paragraph',
          { spans: [{ text: `Drop ${i}` }] },
          { parentBlockId: containerId },
        ),
      ),
    ];

    const current: LocalBlock[] = [
      { id: keepId, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Keep me' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toHaveLength(2);
    expect(ops[0]).toEqual({
      op: 'move',
      blockId: keepId,
      parentBlockId: null,
      afterBlockId: null,
      baseVersion: 1,
    });
    expect(ops[1]).toEqual({
      op: 'delete',
      blockId: containerId,
      baseVersion: 1,
      expectedDescendants: Array.from({ length: 499 }, (_, i) => ({
        blockId: id(i + 3),
        baseVersion: 1,
      })),
    });
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('prioritizes each unblocked deletion while moving children to a new parent in reverse order', () => {
    const content = { spans: [{ text: 'Block' }] };
    const baseline = [
      makeBlock('target', 'toggle', content),
      makeBlock('first', 'toggle', content),
      makeBlock('a', 'paragraph', content, { parentBlockId: 'first' }),
      makeBlock('second', 'toggle', content),
      makeBlock('b', 'paragraph', content, { parentBlockId: 'second' }),
      makeBlock('c', 'paragraph', content, { parentBlockId: 'second' }),
    ];
    const current: LocalBlock[] = [
      { id: 'target', type: 'toggle', parentId: null, content },
      ...['c', 'b', 'a'].map((id) => ({ id, type: 'paragraph' as const, parentId: 'target', content })),
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops.map((op) => [op.op, op.blockId])).toEqual([
      ['move', 'c'],
      ['move', 'b'],
      ['delete', 'second'],
      ['move', 'a'],
      ['delete', 'first'],
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(current.map(({ id, parentId }) => ({ id, parentId })));
  });

  it('moves a deepest child before its ancestor when both move to the same destination', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      ...chain.slice(0, 9).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
      { id: id(10), parentId: cId, type: 'toggle', content: { spans: [{ text: 'X10' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops).toEqual([
      { op: 'move', blockId: id(10), parentBlockId: cId, afterBlockId: null, baseVersion: 1 },
      { op: 'move', blockId: id(1), parentBlockId: cId, afterBlockId: null, baseVersion: 1 },
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('schedules a container delete between evacuating its surviving child and deepening its ancestor', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const sId = id(200);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
      makeBlock(sId, 'paragraph', { spans: [{ text: 'Surviving S' }] }, { parentBlockId: id(9) }),
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      ...chain.slice(0, 8).map((b, i) => ({
        id: b.id,
        parentId: i === 0 ? cId : id(i),
        type: b.type,
        content: b.content,
      })),
      { id: sId, parentId: null, type: 'paragraph', content: { spans: [{ text: 'Surviving S' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(ops.map((o) => `${o.op}:${o.blockId}`)).toEqual([
      `move:${sId}`,
      `delete:${id(9)}`,
      `move:${id(1)}`,
    ]);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((b) => ({ id: b.id, parentId: b.parentId })),
    );
  });

  it('handles the 4-block parent inversion and sibling reorder accurately', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const a = id(1);
    const b = id(2);
    const c = id(3);
    const d = id(4);
    const baseline: BlockResponse[] = [
      makeBlock(a, 'toggle', { spans: [{ text: 'A' }] }),
      makeBlock(b, 'toggle', { spans: [{ text: 'B' }] }, { parentBlockId: a }),
      makeBlock(c, 'toggle', { spans: [{ text: 'C' }] }, { parentBlockId: a }),
      makeBlock(d, 'toggle', { spans: [{ text: 'D' }] }, { parentBlockId: a }),
    ];

    const current: LocalBlock[] = [
      { id: b, parentId: null, type: 'toggle', content: { spans: [{ text: 'B' }] } },
      { id: a, parentId: b, type: 'toggle', content: { spans: [{ text: 'A' }] } },
      { id: d, parentId: b, type: 'toggle', content: { spans: [{ text: 'D' }] } },
      { id: c, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((blk) => ({ id: blk.id, parentId: blk.parentId })),
    );
  });

  it('moves X10 directly under X1 before moving X1 under C so max depth is never exceeded', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      { id: id(1), parentId: cId, type: 'toggle', content: { spans: [{ text: 'X1' }] } },
      { id: id(10), parentId: id(1), type: 'toggle', content: { spans: [{ text: 'X10' }] } },
      ...chain.slice(1, 9).map((blk, i) => ({
        id: blk.id,
        parentId: id(i + 1),
        type: blk.type,
        content: blk.content,
      })),
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((blk) => ({ id: blk.id, parentId: blk.parentId })),
    );
  });

  it('waits for pending sibling anchors to settle before placing dependent moves', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const pId = id(102);
    const rId = id(103);
    const tId = id(104);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      makeBlock(pId, 'paragraph', { spans: [{ text: 'P' }] }, { parentBlockId: cId }),
      makeBlock(rId, 'paragraph', { spans: [{ text: 'R' }] }, { parentBlockId: cId }),
      makeBlock(tId, 'paragraph', { spans: [{ text: 'T' }] }, { parentBlockId: cId }),
      ...chain,
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      { id: rId, parentId: cId, type: 'paragraph', content: { spans: [{ text: 'R' }] } },
      { id: tId, parentId: cId, type: 'paragraph', content: { spans: [{ text: 'T' }] } },
      ...chain.slice(0, 9).map((blk, i) => ({
        id: blk.id,
        parentId: i === 0 ? cId : id(i),
        type: blk.type,
        content: blk.content,
      })),
      { id: pId, parentId: cId, type: 'paragraph', content: { spans: [{ text: 'P' }] } },
      { id: id(10), parentId: cId, type: 'toggle', content: { spans: [{ text: 'X10' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((blk) => ({ id: blk.id, parentId: blk.parentId })),
    );
  });

  it('tracks delayed-delete descendants in the live tree until their ancestor is actually deleted', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const bId = id(102);
    const sId = id(200);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      makeBlock(bId, 'toggle', { spans: [{ text: 'B' }] }),
      ...chain,
      makeBlock(sId, 'paragraph', { spans: [{ text: 'S' }] }, { parentBlockId: id(2) }),
    ];

    const current: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      { id: id(1), parentId: cId, type: 'toggle', content: { spans: [{ text: 'X1' }] } },
      { id: bId, parentId: null, type: 'toggle', content: { spans: [{ text: 'B' }] } },
      { id: sId, parentId: bId, type: 'paragraph', content: { spans: [{ text: 'S' }] } },
    ];

    const ops = diffBlocksToOps(baseline, current);
    expect(simulateApplyOps(baseline, ops)).toEqual(
      current.map((blk) => ({ id: blk.id, parentId: blk.parentId })),
    );
  });

  it('detects unsaved changes via hasBlockChanges without throwing on invalid depth', () => {
    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;
    const cId = id(101);
    const chain: BlockResponse[] = Array.from({ length: 10 }, (_, i) =>
      makeBlock(id(i + 1), 'toggle', { spans: [{ text: `X${i + 1}` }] }, {
        parentBlockId: i === 0 ? null : id(i),
      }),
    );
    const baseline: BlockResponse[] = [
      makeBlock(cId, 'toggle', { spans: [{ text: 'C' }] }),
      ...chain,
    ];
    // Move 10-level chain under C (depth 11 — unsavable) + add a new root block
    const invalidCurrent: LocalBlock[] = [
      { id: cId, parentId: null, type: 'toggle', content: { spans: [{ text: 'C' }] } },
      ...chain.map((blk, i) => ({
        id: blk.id,
        parentId: i === 0 ? cId : id(i),
        type: blk.type,
        content: blk.content,
      })),
      { id: 'tmp-extra', parentId: null, type: 'paragraph', content: { spans: [{ text: 'New' }] } },
    ];

    expect(hasBlockChanges(baseline, invalidCurrent)).toBe(true);
    expect(
      hasBlockChanges(
        baseline,
        baseline.map((b) => ({
          id: b.id,
          parentId: b.parentBlockId,
          type: b.type,
          content: b.content,
        })),
      ),
    ).toBe(false);
  });

  it('produces valid intermediate and final trees across randomized tree mutations', () => {
    let seed = 42;
    const nextRand = () => {
      seed = (seed * 1664525 + 1013904223) >>> 0;
      return seed / 0x100000000;
    };

    const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`;

    for (let trial = 0; trial < 40; trial++) {
      const nodeCount = 8 + Math.floor(nextRand() * 14);
      const baseline: BlockResponse[] = [];
      const depthById = new Map<string, number>();

      for (let i = 1; i <= nodeCount; i++) {
        const candidates = baseline.filter((b) => (depthById.get(b.id) ?? 1) < 6);
        const parent =
          candidates.length > 0 && nextRand() < 0.65
            ? candidates[Math.floor(nextRand() * candidates.length)]!.id
            : null;
        const depth = parent === null ? 1 : (depthById.get(parent) ?? 1) + 1;
        depthById.set(id(i), depth);
        baseline.push(
          makeBlock(id(i), 'toggle', { spans: [{ text: `N${i}` }] }, { parentBlockId: parent }),
        );
      }

      // Build a random valid target tree from surviving + new nodes (max depth 10)
      const surviving = baseline.filter(() => nextRand() > 0.2);
      const newCount = Math.floor(nextRand() * 4);
      const allIds = [
        ...surviving.map((b) => b.id),
        ...Array.from({ length: newCount }, (_, k) => `tmp-${trial}-${k}`),
      ];
      // Shuffle allIds
      for (let i = allIds.length - 1; i > 0; i--) {
        const j = Math.floor(nextRand() * (i + 1));
        [allIds[i], allIds[j]] = [allIds[j]!, allIds[i]!];
      }

      const targetDepth = new Map<string, number>();
      const targetChildren = new Map<string | null, string[]>();
      const placed: string[] = [];

      for (const nodeId of allIds) {
        const validParents = placed.filter((p) => (targetDepth.get(p) ?? 1) < 8);
        const parent =
          validParents.length > 0 && nextRand() < 0.6
            ? validParents[Math.floor(nextRand() * validParents.length)]!
            : null;
        targetDepth.set(nodeId, parent === null ? 1 : (targetDepth.get(parent) ?? 1) + 1);
        const list = targetChildren.get(parent) ?? [];
        list.push(nodeId);
        targetChildren.set(parent, list);
        placed.push(nodeId);
      }

      const current: LocalBlock[] = [];
      const emitPreOrder = (parentId: string | null) => {
        for (const childId of targetChildren.get(parentId) ?? []) {
          current.push({
            id: childId,
            parentId,
            type: 'toggle',
            content: { spans: [{ text: `T-${childId}` }] },
          });
          emitPreOrder(childId);
        }
      };
      emitPreOrder(null);

      const ops = diffBlocksToOps(baseline, current);
      expect(simulateApplyOps(baseline, ops)).toEqual(
        current.map((b) => ({ id: b.id, parentId: b.parentId })),
      );
    }
  });

  it('includes expectedDescendants with versions when deleting a parent subtree', () => {
    const parent = makeBlock(
      '00000000-0000-0000-0000-000000000001',
      'toggle',
      { spans: [{ text: 'Parent' }] },
      { version: 2 },
    );
    const child = makeBlock(
      '00000000-0000-0000-0000-000000000002',
      'toggle',
      { spans: [{ text: 'Child' }] },
      { parentBlockId: parent.id, version: 3 },
    );
    const grandchild = makeBlock(
      '00000000-0000-0000-0000-000000000003',
      'paragraph',
      { spans: [{ text: 'Grandchild' }] },
      { parentBlockId: child.id, version: 5 },
    );

    const ops = diffBlocksToOps([parent, child, grandchild], []);
    expect(ops).toEqual([
      {
        op: 'delete',
        blockId: parent.id,
        baseVersion: 2,
        expectedDescendants: [
          { blockId: child.id, baseVersion: 3 },
          { blockId: grandchild.id, baseVersion: 5 },
        ],
      },
    ]);
  });

  it('excludes surviving moved-out children from expectedDescendants on late parent delete', () => {
    const parent = makeBlock(
      '00000000-0000-0000-0000-000000000001',
      'toggle',
      { spans: [{ text: 'Parent' }] },
      { version: 1 },
    );
    const keptChild = makeBlock(
      '00000000-0000-0000-0000-000000000002',
      'paragraph',
      { spans: [{ text: 'Keep' }] },
      { parentBlockId: parent.id, version: 4 },
    );
    const droppedChild = makeBlock(
      '00000000-0000-0000-0000-000000000003',
      'paragraph',
      { spans: [{ text: 'Drop' }] },
      { parentBlockId: parent.id, version: 2 },
    );

    const ops = diffBlocksToOps(
      [parent, keptChild, droppedChild],
      [
        {
          id: keptChild.id,
          parentId: null,
          type: 'paragraph',
          content: { spans: [{ text: 'Keep' }] },
        },
      ],
    );

    const deleteOp = ops.find((op) => op.op === 'delete' && op.blockId === parent.id);
    expect(deleteOp).toEqual({
      op: 'delete',
      blockId: parent.id,
      baseVersion: 1,
      expectedDescendants: [{ blockId: droppedChild.id, baseVersion: 2 }],
    });
    expect(simulateApplyOps([parent, keptChild, droppedChild], ops)).toEqual([
      { id: keptChild.id, parentId: null },
    ]);
  });

  it('new_block_reuses_uuid_after_failed_save', () => {
    const editor = new Editor({
      extensions: createEditorExtensions({
        getPlaceholder: () => '',
        getExpandLabel: () => '',
        getCollapseLabel: () => '',
      }),
      content: { type: 'doc', content: [{ type: 'paragraph' }] },
    });
    try {
      editor.commands.insertContent('A');
      const firstOps = diffBlocksToOps([], docToFlatBlocks(editor.getJSON()));
      expect(firstOps).toHaveLength(1);
      const firstId = firstOps[0]!.blockId;
      expect(firstId && isGuid(firstId)).toBe(true);

      editor.commands.insertContent('B');
      editor.commands.enter();
      editor.commands.insertContent('C');
      const secondOps = diffBlocksToOps([], docToFlatBlocks(editor.getJSON()));
      expect(secondOps).toHaveLength(2);
      expect(secondOps[0]!.blockId).toBe(firstId);
      expect(secondOps[1]!.blockId && isGuid(secondOps[1]!.blockId)).toBe(true);
      expect(secondOps[1]!.blockId).not.toBe(firstId);
    } finally {
      editor.destroy();
    }
  });

  it('repairs duplicate IDs before typing and after structural edits in the same transaction', () => {
    const id = '22222222-2222-4222-8222-222222222222';
    const paragraph = { type: 'paragraph', attrs: { blockId: id } };
    const editor = new Editor({
      extensions: createEditorExtensions({
        getPlaceholder: () => '',
        getExpandLabel: () => '',
        getCollapseLabel: () => '',
      }),
      content: { type: 'doc', content: [paragraph, paragraph] },
    });
    const ids = () => docToFlatBlocks(editor.getJSON()).map((block) => block.id);
    try {
      editor.commands.insertContent('A');
      const initial = ids();
      expect(initial[0]).toBe(id);
      expect(initial[1]).not.toBe(id);
      expect(initial.every(isGuid)).toBe(true);

      editor.commands.insertContent('B');
      expect(ids()).toEqual(initial);
      const tr = editor.state.tr.insertText('C');
      tr.insert(tr.doc.content.size, tr.doc.child(0));
      editor.view.dispatch(tr);
      const after = ids();
      expect(after.slice(0, 2)).toEqual(initial);
      expect(new Set(after).size).toBe(3);
      expect(after.every(isGuid)).toBe(true);
    } finally {
      editor.destroy();
    }
  });

  it('pasted_blocks_receive_new_uuids', () => {
    const sourceIds = [
      '22222222-2222-4222-8222-222222222222',
      '33333333-3333-4333-8333-333333333333',
      '44444444-4444-4444-8444-444444444444',
    ];
    const extOptions = {
      getPlaceholder: () => '',
      getExpandLabel: () => '',
      getCollapseLabel: () => '',
    };
    const source = new Editor({
      extensions: createEditorExtensions(extOptions),
      content: {
        type: 'doc',
        content: sourceIds.map((id, i) => ({
          type: 'paragraph',
          attrs: { blockId: id },
          content: [{ type: 'text', text: `Paragraph ${i + 1}` }],
        })),
      },
    });
    const destination = new Editor({
      extensions: createEditorExtensions(extOptions),
      content: { type: 'doc', content: [{ type: 'paragraph' }] },
    });
    try {
      source.commands.selectAll();
      const clipboard = source.view.serializeForClipboard(source.state.selection.content());
      destination.view.pasteHTML(clipboard.dom.innerHTML, new Event('paste') as ClipboardEvent);

      const ops = diffBlocksToOps([], docToFlatBlocks(destination.getJSON()));
      expect(ops).toHaveLength(3);
      for (const op of ops) {
        expect(op.blockId && isGuid(op.blockId)).toBe(true);
        expect(sourceIds).not.toContain(op.blockId);
      }
      expect(new Set(ops.map((op) => op.blockId)).size).toBe(3);
    } finally {
      source.destroy();
      destination.destroy();
    }
  });
});

function simulateApplyOps(
  baseline: readonly BlockResponse[],
  ops: readonly BlockOpRequest[],
): { id: string; parentId: string | null }[] {
  const MAX_DEPTH = 10;
  const nodes = new Map<string, { id: string; parentId: string | null; version: number }>();
  const childrenByParent = new Map<string | null, string[]>();

  const getChildren = (parentId: string | null): string[] => {
    let list = childrenByParent.get(parentId);
    if (!list) {
      list = [];
      childrenByParent.set(parentId, list);
    }
    return list;
  };

  for (const b of baseline) {
    nodes.set(b.id, { id: b.id, parentId: b.parentBlockId, version: b.version });
    getChildren(b.parentBlockId).push(b.id);
  }

  const depthOf = (id: string): number => {
    let depth = 0;
    let cur: string | null = id;
    while (cur !== null) {
      depth++;
      if (depth > MAX_DEPTH + 10) throw new Error(`Cycle detected at ${id}`);
      cur = nodes.get(cur)?.parentId ?? null;
    }
    return depth;
  };

  const maxSubtreeDepth = (id: string): number => {
    let max = depthOf(id);
    for (const childId of getChildren(id)) {
      const d = maxSubtreeDepth(childId);
      if (d > max) max = d;
    }
    return max;
  };

  for (const op of ops) {
    if (op.op === 'insert') {
      const newId = op.tempId!;
      const parentId = op.parentBlockId ?? null;
      if (parentId !== null && !nodes.has(parentId)) {
        throw new Error(`Insert parent not found: ${parentId}`);
      }
      nodes.set(newId, { id: newId, parentId, version: 1 });
      const siblings = getChildren(parentId);
      if (op.afterBlockId === null || op.afterBlockId === undefined) {
        siblings.unshift(newId);
      } else {
        const idx = siblings.indexOf(op.afterBlockId);
        if (idx < 0) throw new Error(`Insert afterBlockId not found: ${op.afterBlockId}`);
        siblings.splice(idx + 1, 0, newId);
      }
      if (depthOf(newId) > MAX_DEPTH) {
        throw new Error(`Max depth exceeded on insert ${newId}`);
      }
    } else if (op.op === 'move') {
      const node = nodes.get(op.blockId!);
      if (!node) throw new Error(`Move target not found: ${op.blockId}`);
      if (node.version !== op.baseVersion) {
        throw new Error(`Version mismatch on move ${op.blockId}`);
      }
      const targetParent = op.parentBlockId ?? null;
      if (targetParent !== null && !nodes.has(targetParent)) {
        throw new Error(`Move parent not found: ${targetParent}`);
      }
      const oldSiblings = getChildren(node.parentId);
      const oldIdx = oldSiblings.indexOf(node.id);
      if (oldIdx >= 0) oldSiblings.splice(oldIdx, 1);

      node.parentId = targetParent;
      node.version += 1;
      const targetSiblings = getChildren(targetParent);
      if (op.afterBlockId === null || op.afterBlockId === undefined) {
        targetSiblings.unshift(node.id);
      } else {
        const idx = targetSiblings.indexOf(op.afterBlockId);
        if (idx < 0) throw new Error(`Move afterBlockId not found: ${op.afterBlockId}`);
        targetSiblings.splice(idx + 1, 0, node.id);
      }
      if (maxSubtreeDepth(node.id) > MAX_DEPTH) {
        throw new Error(`Max depth exceeded on move ${node.id} under ${targetParent}`);
      }
    } else if (op.op === 'delete') {
      const node = nodes.get(op.blockId!);
      if (!node) throw new Error(`Delete target not found: ${op.blockId}`);
      if (node.version !== op.baseVersion) {
        throw new Error(`Version mismatch on delete ${op.blockId}`);
      }
      const actualDescendants: { id: string; version: number }[] = [];
      const collectDescendants = (id: string) => {
        for (const childId of getChildren(id)) {
          const child = nodes.get(childId)!;
          actualDescendants.push({ id: child.id, version: child.version });
          collectDescendants(childId);
        }
      };
      collectDescendants(node.id);
      const expected = op.expectedDescendants ?? [];
      if (actualDescendants.length !== expected.length) {
        throw new Error(
          `Expected descendant count mismatch on delete ${op.blockId}: expected ${expected.length}, actual ${actualDescendants.length}`,
        );
      }
      const expectedMap = new Map(expected.map((item) => [item.blockId, item.baseVersion]));
      for (const desc of actualDescendants) {
        if (expectedMap.get(desc.id) !== desc.version) {
          throw new Error(`Expected descendant mismatch on delete ${op.blockId}: ${desc.id}`);
        }
      }
      const removeSubtree = (id: string) => {
        for (const childId of [...getChildren(id)]) {
          removeSubtree(childId);
        }
        childrenByParent.delete(id);
        nodes.delete(id);
      };
      const parentSiblings = getChildren(node.parentId);
      const idx = parentSiblings.indexOf(node.id);
      if (idx >= 0) parentSiblings.splice(idx, 1);
      removeSubtree(node.id);
    } else if (op.op === 'update') {
      const node = nodes.get(op.blockId!);
      if (!node) throw new Error(`Update target not found: ${op.blockId}`);
      if (node.version !== op.baseVersion) {
        throw new Error(`Version mismatch on update ${op.blockId}`);
      }
      node.version += 1;
    }
  }

  const flattened: { id: string; parentId: string | null }[] = [];
  const visit = (parentId: string | null) => {
    for (const childId of getChildren(parentId)) {
      flattened.push({ id: childId, parentId });
      visit(childId);
    }
  };
  visit(null);
  return flattened;
}
