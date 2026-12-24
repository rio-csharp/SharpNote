import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  resetEditorFontSizeStoreForTest,
  useEditorFontSizeStore,
} from '@core/editor/editor-font-size-store';
import { EditorHeaderActions } from './EditorHeaderActions';

describe('EditorHeaderActions font size control', () => {
  afterEach(() => {
    localStorage.clear();
    resetEditorFontSizeStoreForTest();
  });

  it('switches document font size and persists selection to localStorage', async () => {
    const user = userEvent.setup();
    render(
      <EditorHeaderActions
        isEditing={false}
        canEdit={false}
        saving={false}
        exporting={false}
        menuOpen={false}
        onStartEditing={vi.fn()}
        onCancel={vi.fn()}
        onSave={vi.fn()}
        onToggleMenu={vi.fn()}
        onOpenImport={vi.fn()}
        onExport={vi.fn()}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Font size' }));
    expect(screen.getByRole('menuitemradio', { name: 'Default' })).toHaveAttribute(
      'aria-checked',
      'true',
    );

    await user.click(screen.getByRole('menuitemradio', { name: 'Large' }));
    expect(screen.getByRole('menuitemradio', { name: 'Large' })).toHaveAttribute(
      'aria-checked',
      'true',
    );
    expect(useEditorFontSizeStore.getState().fontSize).toBe('lg');
    expect(localStorage.getItem('sharpnote.editorFontSize')).toBe('lg');
  });
});
