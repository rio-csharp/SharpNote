# Pages & Hierarchy — Requirements

## P-01 — One page type

Every page can contain both body content and child pages. A page may have either, both or neither. Users can organize child pages under a parent with no body and add text to that parent later without converting it or moving its children. Creating a page does not require choosing between a document and a folder.

**Acceptance:** Create a page, add a child while the parent is empty, then write and clear the parent's body. The parent remains the same page and the child stays under it throughout.

### Empty parent pages

When a page has no body content but has visible children, show links to its direct children in page-tree order. The owner can start writing without converting the page. Once the page has body content, show the body instead of the automatic directory. The directory is navigation, not saved content or a separate page setting.

**Acceptance:** Open an empty parent as a reader and follow a child link. As the owner, add body content and then clear it. The directory disappears and returns without changing the children or creating body content.

## P-02 — Page depth

A notebook supports up to ten levels of pages. Root pages are level one; the notebook itself does not count. The same fixed limit applies to every client and MCP. Creating or moving a page must respect the limit for the entire affected subtree. Reject an operation that would exceed the limit with a clear message. Do not silently relocate or split the subtree. Restoring a valid subtree at the notebook root cannot increase its depth.

**Acceptance:** A page at level ten is valid. Creating a child below it fails. Moving a subtree whose deepest page would land at level eleven fails without changing its location or hierarchy.

## P-03 — Page titles

Every saved page requires a title of 1–200 characters after trimming leading and trailing whitespace. Preserve internal spacing and case. Titles may repeat anywhere in a notebook, including among siblings.

**Acceptance:** Create two siblings with the same title. Both remain independently accessible. Creating or renaming a page with only whitespace or more than 200 characters after trimming fails.

## P-04 — Page addresses

A page has a readable, flat address: `/n/{userName}/{notebookSlug}/{pageSlug}`. The page slug is unique within the notebook, including pages in trash. It contains at most 80 characters: lowercase ASCII letters and digits in groups separated by single hyphens. Parent paths are not part of the URL.

- Web creation asks only for a title. The REST API and MCP may supply an explicit slug at creation. Reject invalid or taken explicit slugs rather than silently substituting a different address.
- Generate the slug from the title when none is supplied. Use a random suffix for collisions and a random fallback such as `page-8k3mx7` when the title yields no usable characters. Keep the result within the length limit. Do not require sequential numbering, translation or transliteration.
- Renaming a page, moving it within its notebook or changing an ancestor's address leaves its slug unchanged. The owner can explicitly change the page address. Warn that old links will stop pointing to this page and the old address may be reused. Release the old slug immediately without an alias or redirect.
- Trash reserves the slug, restore preserves it and permanent deletion releases it.

**Acceptance:** Create two pages with the same title under different parents and a page titled entirely in Chinese. All receive distinct, valid addresses. Move and rename a page and verify its address still works. Reject explicit reuse of its slug while it is in trash. Restore it, change its address and verify the old slug can be assigned to another page without redirecting.

## P-05 — Optional page icon

The owner can set, replace or remove a single emoji icon independently of the page title. Use the same emoji rules as notebook icons. A multi-code-point emoji can be one icon. Show the selected icon beside the title in the page tree. Inline creation still requires only a title. Custom image uploads and cover images are outside scope.

**Acceptance:** Create a page without an icon, set an icon, rename the page, then replace and remove the icon. Renaming preserves the icon. Icon changes leave the title and page address unchanged.

## P-06 — Inline page creation and renaming

On the web, starting a root or child page shows a temporary naming field directly in the page tree at the intended level, not a dialog. Until the user provides a valid title and confirms creation, the item exists only in the interface. Finishing without a name cancels creation, including when the input contains only whitespace.

**Acceptance:** Start adding a child, leave the name blank and finish. The temporary item disappears without a create request, a saved placeholder or a trash entry. Entering and confirming a valid title creates one page under the selected parent.

Focus the temporary field immediately and expand the parent when adding a child. Enter or leaving the field confirms a valid title; Escape cancels even when a title has been typed. Confirming an input method candidate must not submit the page. Prevent duplicate submissions while a request is pending. After successful creation, open the new page ready for writing.

Owners can rename a page in the tree from its menu or with F2 on the selected page. Select the existing title for editing. Enter saves; Escape or a blank title restores the original. An unchanged title sends no request. For both operations, show validation and save errors inline and keep the entered text available for correction or retry.

**Acceptance:** Confirm a Chinese input candidate without creating a page. Press Enter and move focus away; only one page is created and opened. Confirm a different valid title by leaving the field alone. Rename with F2 and check cancellation, unchanged input and a failed save.

## P-07 — Manual page order

The notebook owner controls the order of root pages and of children under each parent. All readers see the same relative order for pages they can access. The page tree and automatic child directories use this order. There are no alternate sorting modes, per-viewer preferences or page pins.

By default, append a new page at the end of its sibling list. Bring the inline naming field into view and focus it. Editing content, changing a title, icon or address, and reading a page do not reorder it.

**Acceptance:** Add a root page and a child to a populated notebook. Each appears last at its own level. Move a root page to the first position and rename it. Reopen the notebook as the owner and as a reader. Both see the same order and open the new first page.

## P-08 — Moving pages

The owner can move a page and its entire active subtree within the same notebook without a confirmation step. Preserve descendant order, page identities, creation times, content, icons, slugs and links. Moving to the current position has no effect. Cross-notebook moves, bulk moves and page-tree cut and paste are outside scope.

- Drag before or after a page to reorder, onto a page to append as its last child, or to the root drop area to append at the top level. Show the intended placement before the drop.
- Offer a keyboard- and touch-accessible **Move to** action with a searchable destination tree and a notebook root option. Append to the selected destination.
- Reject moves into the page itself or any descendant, moves involving a trashed source or destination, and moves exceeding ten levels. Reject invalid or conflicting moves without applying partial changes. Explain the failure to the owner.

**Acceptance:** Move a parent with two children using both drag and **Move to**. Verify child order, links and content survive the move. Return it to the root. Attempt a cycle, a cross-notebook move and a move that would place a descendant at level eleven. None changes the hierarchy.

## P-09 — No archive state

Pages are either active or in trash. There is no separate archive action, archived view or visibility preference. Owners can organize older notes under an ordinary parent page. Collapsing a branch does not change access or search visibility.

**Acceptance:** Every active page is available in the unfiltered tree without an archive toggle. A collapsed subtree remains searchable and accessible by direct link.

## P-10 — Page trash

Trashing a page removes it and all its active descendants from the tree as one recoverable entry. Previously trashed descendants remain separate entries. The owner sees one metadata-only entry per trashed subtree, identified by its root. No one can open trashed content, including via direct links, search or MCP. Entries do not expire automatically.

**Acceptance:** Trash a child, then its parent. The owner sees two entries. Neither appears in the active tree, and neither can be read through its old link. Trashing a parent with several active children produces only one new entry.

## P-11 — Restore to the root

Restoring an entry always appends its root to the top level of the same notebook, even when the original parent still exists. Restore the entire entry together, preserving its internal hierarchy, sibling order, content and slugs. Do not restore the former parent relationship or former sibling position. The owner can move the restored branch afterward.

**Acceptance:** Restore a nested branch while its former parent is still active. It appears after the last root page with its children in their original order. Separately trashed descendants stay in trash. Restoring them later appends each entry independently at the root.

## P-12 — Permanent deletion

Only the owner using a first-party client can permanently delete a page subtree, and only as a single trash entry. Deletion is irreversible and applies to the entire selected entry, not to separate entries. No bulk empty-trash operation is available. MCP may trash and restore within the caller's permissions but must neither offer nor execute permanent page deletion.

**Acceptance:** Reject permanent deletion of an active page, an individual descendant within a trashed entry or any page via MCP. Permanently deleting a trashed parent does not prevent restoring a child that was trashed separately.

### Web confirmation rules

- Move a page with no active children to trash immediately. For a branch, ask for confirmation and show the page title and the number of all affected descendants, including nested pages. Exclude independently trashed pages. Count the complete active branch even if a search filter or collapsed node hides some descendants.
- Restore a trash entry without a confirmation step.
- Always confirm permanent deletion. Identify the selected page and the full descendant count, warn that deletion is irreversible and do not require typing the title.

A permanent deletion confirmation applies only to the selected occurrence in trash. If someone restores the page and trashes it again, an earlier confirmation cannot delete the new entry. Refresh the list and require a new confirmation.

**Acceptance:** Open a deletion confirmation in one tab, restore the branch in another, add a child and trash the branch again. Confirm in the first tab. The new branch and child must survive, and the refreshed entry must show the new count.

**Acceptance:** Trashing a leaf requires no dialog. For a parent with one child and one grandchild, both the trash and permanent-delete confirmations report two descendants. Cancelling either action leaves the entire entry unchanged.

## P-13 — Opening a notebook

Opening a notebook without a specific page automatically displays the first visible page in tree order. An empty parent is a valid first page and shows its child links. A link to a specific page opens that page instead. Do not store or restore the last visited page as the notebook entry point.

**Acceptance:** Open a notebook whose first page is an empty parent. Its directory appears without a click in the sidebar. Follow a direct link to a different page and verify that the first page does not replace it. Reopen the notebook without a page in the URL and verify that the first page appears again.

## P-14 — Page links and auxiliary actions

Anyone who can read an active page can copy its full, canonical URL. Copying a link does not grant access. Never include a notebook access code, credentials or temporary view state. Sharing permissions remain at notebook level; only the notebook owner's separate sharing controls can generate a code-bearing share link.

Use ordinary page links in the tree so browser commands such as opening in a new tab and copying the link address work without an application tab manager. Page duplication, bulk page actions, favorites and independent page sharing are outside scope.

**Acceptance:** Enter a private notebook using an access code and copy a child page link. The copied URL contains only the page address. Opening it in a session without independent authorization or a code does not disclose content. An authorized reader can open that page directly in a new tab.
