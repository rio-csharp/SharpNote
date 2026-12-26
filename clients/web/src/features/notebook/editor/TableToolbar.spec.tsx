import { Editor } from '@tiptap/react';
import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import {
  blocksToDoc,
  docToNativeDocument,
  serializeDraftForDownload,
} from './block-adapter';
import { createEditorExtensions } from './create-extensions';
import { TableToolbar } from './TableToolbar';

describe('TableToolbar & Native draft export', () => {
  let editor: Editor | null = null;

  afterEach(() => {
    editor?.destroy();
    editor = null;
    resetI18nStoreForTest();
  });

  it('exposes active column alignment via aria-pressed and supports arrow-key navigation', async () => {
    const user = userEvent.setup();
    const doc = blocksToDoc([
      {
        id: '00000000-0000-0000-0000-000000000010',
        parentBlockId: null,
        type: 'table',
        content: {
          alignments: ['center', 'right'],
          header: [[{ text: 'Col A' }], [{ text: 'Col B' }]],
          rows: [[[{ text: '1' }], [{ text: '2' }]]],
        },
        version: 1,
      },
    ]);

    editor = new Editor({
      extensions: createEditorExtensions({
        getPlaceholder: () => '',
        getExpandLabel: () => 'Expand',
        getCollapseLabel: () => 'Collapse',
      }),
      content: doc,
    });

    // Place selection inside the first table header cell ("Col A")
    editor.commands.setTextSelection(4);

    render(<TableToolbar editor={editor} />);

    const toolbar = screen.getByRole('toolbar', { name: 'Table toolbar' });
    expect(toolbar).toBeInTheDocument();

    const alignLeft = screen.getByRole('button', { name: 'Align left' });
    const alignCenter = screen.getByRole('button', { name: 'Align center' });
    const alignRight = screen.getByRole('button', { name: 'Align right' });

    expect(alignCenter).toHaveAttribute('aria-pressed', 'true');
    expect(alignLeft).toHaveAttribute('aria-pressed', 'false');
    expect(alignRight).toHaveAttribute('aria-pressed', 'false');

    alignLeft.focus();
    await user.keyboard('{ArrowRight}');
    expect(alignCenter).toHaveFocus();
    await user.keyboard('{ArrowRight}');
    expect(alignRight).toHaveFocus();
    await user.keyboard('{ArrowLeft}');
    expect(alignCenter).toHaveFocus();

    await act(async () => {
      await user.click(alignRight);
    });
    expect(alignRight).toHaveAttribute('aria-pressed', 'true');
    expect(alignCenter).toHaveAttribute('aria-pressed', 'false');
  });

  it('serializes Tiptap drafts into importable Native JSON (.sharpnote) and falls back on malformed JSON', () => {
    const doc = blocksToDoc([
      {
        id: '00000000-0000-0000-0000-000000000001',
        parentBlockId: null,
        type: 'quote',
        content: { spans: [{ text: 'Parent quote' }] },
        version: 1,
      },
      {
        id: '00000000-0000-0000-0000-000000000002',
        parentBlockId: '00000000-0000-0000-0000-000000000001',
        type: 'paragraph',
        content: { spans: [{ text: 'Nested paragraph' }] },
        version: 1,
      },
      {
        id: '00000000-0000-0000-0000-000000000003',
        parentBlockId: null,
        type: 'table',
        content: {
          alignments: ['left'],
          header: null,
          rows: [[[{ text: 'Cell' }]]],
        },
        version: 1,
      },
    ]);

    const native = docToNativeDocument(doc);
    expect(native).toEqual({
      schemaVersion: 1,
      blocks: [
        {
          type: 'quote',
          content: { spans: [{ text: 'Parent quote', marks: [] }] },
          children: [
            {
              type: 'paragraph',
              content: { spans: [{ text: 'Nested paragraph', marks: [] }] },
              children: [],
            },
          ],
        },
        {
          type: 'table',
          content: {
            alignments: ['left'],
            rows: [[[{ text: 'Cell', marks: [] }]]],
          },
          children: [],
        },
      ],
    });

    const fromStored = serializeDraftForDownload(JSON.stringify(doc));
    expect(fromStored?.extension).toBe('sharpnote');
    expect(JSON.parse(fromStored!.content)).toEqual(native);

    const malformed = serializeDraftForDownload('{not-valid-json');
    expect(malformed).toEqual({ content: '{not-valid-json', extension: 'json' });
  });
});
