import { Extension } from '@tiptap/react';
import { Plugin, PluginKey } from '@tiptap/pm/state';
import { createTempBlockId } from './block-adapter';

const BLOCK_ID_NODE_TYPES = [
  'paragraph',
  'heading',
  'blockquote',
  'callout',
  'toggleBlock',
  'footnoteBlock',
  'listItem',
  'taskItem',
  'codeBlock',
  'horizontalRule',
  'table',
  'imageBlock',
  'audioBlock',
  'mathBlock',
];

const BLOCK_ID_SET = new Set(BLOCK_ID_NODE_TYPES);
const blockIdPluginKey = new PluginKey('sharpnoteBlockId');

export const BlockIdExtension = Extension.create({
  name: 'sharpnoteBlockId',

  addGlobalAttributes() {
    return [
      {
        types: BLOCK_ID_NODE_TYPES,
        attributes: {
          blockId: {
            default: null,
            parseHTML: (element) => element.getAttribute('data-block-id'),
            renderHTML: (attributes: { blockId?: string | null }) =>
              attributes.blockId ? { 'data-block-id': attributes.blockId } : {},
          },
        },
      },
    ];
  },

  addProseMirrorPlugins() {
    return [
      new Plugin({
        key: blockIdPluginKey,
        appendTransaction(transactions, _oldState, newState) {
          if (!transactions.some((tr) => tr.docChanged)) {
            return null;
          }

          const seen = new Set<string>();
          let tr = newState.tr;
          let modified = false;

          newState.doc.descendants((node, pos) => {
            if (!BLOCK_ID_SET.has(node.type.name)) {
              return true;
            }

            const rawId: unknown = node.attrs['blockId'];
            const currentId = typeof rawId === 'string' && rawId.length > 0 ? rawId : null;

            if (!currentId || seen.has(currentId)) {
              const nextId = createTempBlockId();
              seen.add(nextId);
              tr = tr.setNodeMarkup(pos, undefined, {
                ...node.attrs,
                blockId: nextId,
              });
              modified = true;
            } else {
              seen.add(currentId);
            }

            return true;
          });

          return modified ? tr : null;
        },
      }),
    ];
  },
});
