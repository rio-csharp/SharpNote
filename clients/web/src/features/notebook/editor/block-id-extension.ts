import { Extension } from '@tiptap/react';
import { Fragment, Slice, type Node as ProseMirrorNode } from '@tiptap/pm/model';
import { Plugin, PluginKey, type Transaction } from '@tiptap/pm/state';
import { ReplaceStep } from '@tiptap/pm/transform';
import { isGuid } from './block-adapter';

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

function stripBlockIdsFromFragment(fragment: Fragment): Fragment {
  let changed = false;
  const children: ProseMirrorNode[] = [];
  fragment.forEach((node) => {
    const nextContent =
      node.content.childCount > 0 ? stripBlockIdsFromFragment(node.content) : node.content;
    const hasBlockId = BLOCK_ID_SET.has(node.type.name) && node.attrs['blockId'] != null;
    if (hasBlockId || nextContent !== node.content) {
      changed = true;
      const nextAttrs = hasBlockId ? { ...node.attrs, blockId: null } : node.attrs;
      children.push(node.type.create(nextAttrs, nextContent, node.marks));
    } else {
      children.push(node);
    }
  });
  return changed ? Fragment.fromArray(children) : fragment;
}

function onlyChangesText(tr: Transaction): boolean {
  return tr.steps.every((step, index) => {
    if (!(step instanceof ReplaceStep)) return false;
    const { from, to, slice } = step;
    if (slice.openStart || slice.openEnd || slice.content.childCount > 1) return false;
    if (slice.content.firstChild && !slice.content.firstChild.isText) return false;
    const start = tr.docs[index]!.resolve(from);
    return start.parent.isTextblock && to <= start.end();
  });
}

export const BlockIdExtension = Extension.create({
  name: 'sharpnoteBlockId',

  addGlobalAttributes() {
    return [
      {
        types: ['listItem'],
        attributes: {
          start: { default: null, rendered: false, keepOnSplit: false },
        },
      },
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
    // Initial content and replaced editor states may still contain missing or duplicate IDs.
    let checkedDoc: ProseMirrorNode | undefined;
    return [
      new Plugin({
        key: blockIdPluginKey,
        props: {
          transformPasted(slice, view) {
            if (view.dragging?.move) {
              return slice;
            }
            const stripped = stripBlockIdsFromFragment(slice.content);
            return stripped === slice.content
              ? slice
              : new Slice(stripped, slice.openStart, slice.openEnd);
          },
        },
        appendTransaction(transactions, oldState, newState) {
          if (!transactions.some((tr) => tr.docChanged)) {
            return null;
          }

          if (oldState.doc === checkedDoc && transactions.every(onlyChangesText)) {
            checkedDoc = newState.doc;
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

            if (!currentId || !isGuid(currentId) || seen.has(currentId)) {
              const nextId = crypto.randomUUID();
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

          checkedDoc = tr.doc;
          return modified ? tr : null;
        },
      }),
    ];
  },
});
