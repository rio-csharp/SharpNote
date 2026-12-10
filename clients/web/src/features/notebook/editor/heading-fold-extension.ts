import { Extension } from '@tiptap/react';
import { Plugin, PluginKey } from '@tiptap/pm/state';
import { Decoration, DecorationSet } from '@tiptap/pm/view';

const headingFoldPluginKey = new PluginKey<Set<string>>('sharpnoteHeadingFold');

interface FoldMeta {
  toggle?: string;
  expandAll?: boolean;
}

function getHeadingKey(attrs: Record<string, unknown>, pos: number): string {
  const rawId = attrs['blockId'];
  return typeof rawId === 'string' && rawId.length > 0 ? rawId : `heading-pos-${pos}`;
}

function getHeadingLevel(attrs: Record<string, unknown>): number {
  const rawLevel = attrs['level'];
  return typeof rawLevel === 'number' ? rawLevel : 1;
}

export interface HeadingFoldOptions {
  getExpandLabel: () => string;
  getCollapseLabel: () => string;
}

export const HeadingFoldExtension = Extension.create<HeadingFoldOptions>({
  name: 'sharpnoteHeadingFold',

  addOptions() {
    return {
      getExpandLabel: () => 'Expand section',
      getCollapseLabel: () => 'Collapse section',
    };
  },

  addProseMirrorPlugins() {
    const { getExpandLabel, getCollapseLabel } = this.options;
    return [
      new Plugin<Set<string>>({
        key: headingFoldPluginKey,

        state: {
          init: () => new Set<string>(),
          apply(tr, prev) {
            const meta = tr.getMeta(headingFoldPluginKey) as FoldMeta | undefined;
            if (!meta) {
              return prev;
            }
            if (meta.expandAll) {
              return prev.size === 0 ? prev : new Set<string>();
            }
            if (!meta.toggle) {
              return prev;
            }
            const next = new Set(prev);
            if (next.has(meta.toggle)) {
              next.delete(meta.toggle);
            } else {
              next.add(meta.toggle);
            }
            return next;
          },
        },

        view(editorView) {
          const onReveal = () => {
            editorView.dispatch(
              editorView.state.tr.setMeta(headingFoldPluginKey, { expandAll: true }),
            );
          };
          editorView.dom.addEventListener('sharpnote:reveal-heading', onReveal);
          return {
            destroy() {
              editorView.dom.removeEventListener('sharpnote:reveal-heading', onReveal);
            },
          };
        },

        props: {
          decorations(state) {
            const collapsed = headingFoldPluginKey.getState(state);
            if (!collapsed) {
              return DecorationSet.empty;
            }

            const decorations: Decoration[] = [];
            let hiddenUntilLevel: number | null = null;
            let offset = 0;

            for (let i = 0; i < state.doc.childCount; i += 1) {
              const child = state.doc.child(i);
              const pos = offset;
              const end = pos + child.nodeSize;
              offset = end;

              const isHeading = child.type.name === 'heading';
              const level = isHeading ? getHeadingLevel(child.attrs) : 7;

              if (hiddenUntilLevel !== null) {
                if (isHeading && level <= hiddenUntilLevel) {
                  hiddenUntilLevel = null;
                } else {
                  decorations.push(
                    Decoration.node(pos, end, {
                      class: 'sn-heading-folded-child',
                    }),
                  );
                  continue;
                }
              }

              if (isHeading) {
                const key = getHeadingKey(child.attrs, pos);
                const isCollapsed = collapsed.has(key);

                decorations.push(
                  Decoration.node(pos, end, {
                    class: isCollapsed
                      ? 'sn-heading-foldable sn-heading-collapsed'
                      : 'sn-heading-foldable',
                  }),
                );

                decorations.push(
                  Decoration.widget(
                    pos + 1,
                    (view) => {
                      const button = document.createElement('button');
                      button.type = 'button';
                      button.className = 'sn-heading-fold-btn';
                      button.contentEditable = 'false';
                      button.setAttribute(
                        'aria-label',
                        isCollapsed ? getExpandLabel() : getCollapseLabel(),
                      );
                      button.setAttribute('aria-expanded', isCollapsed ? 'false' : 'true');
                      button.innerHTML =
                        '<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M8 5v14l11-7z"/></svg>';
                      button.addEventListener('mousedown', (event) => {
                        event.preventDefault();
                        event.stopPropagation();
                      });
                      button.addEventListener('click', (event) => {
                        event.preventDefault();
                        event.stopPropagation();
                        view.dispatch(
                          view.state.tr.setMeta(headingFoldPluginKey, { toggle: key }),
                        );
                      });
                      return button;
                    },
                    { side: -1, ignoreSelection: true },
                  ),
                );

                if (isCollapsed) {
                  hiddenUntilLevel = level;
                }
              }
            }

            return DecorationSet.create(state.doc, decorations);
          },
        },
      }),
    ];
  },
});
