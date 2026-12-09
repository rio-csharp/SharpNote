import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { Modal } from './Modal';

function ModalHarness({ autoFocus = true }: { autoFocus?: boolean }) {
  const [open, setOpen] = useState(false);

  return (
    <div>
      <button type="button" onClick={() => setOpen(true)}>
        Open modal
      </button>
      {open && (
        <Modal title="Dialog title" onClose={() => setOpen(false)}>
          <button type="button">First</button>
          <input aria-label="Target field" data-autofocus={autoFocus ? '' : undefined} />
        </Modal>
      )}
    </div>
  );
}

describe('Modal', () => {
  beforeEach(() => {
    resetI18nStoreForTest();
    document.body.style.overflow = '';
  });

  it('uses an h2 heading, focuses the autofocus element, locks body scroll, and restores focus on close', async () => {
    const user = userEvent.setup();
    render(<ModalHarness />);

    const trigger = screen.getByRole('button', { name: 'Open modal' });
    await user.click(trigger);

    expect(screen.getByRole('heading', { level: 2, name: 'Dialog title' })).toBeInTheDocument();
    expect(screen.getByLabelText('Target field')).toHaveFocus();
    expect(document.body.style.overflow).toBe('hidden');

    await user.click(screen.getByRole('button', { name: 'Close' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(document.body.style.overflow).toBe('');
    expect(trigger).toHaveFocus();
  });

  it('falls back to the first focusable body control when data-autofocus is absent', async () => {
    const user = userEvent.setup();
    render(<ModalHarness autoFocus={false} />);

    await user.click(screen.getByRole('button', { name: 'Open modal' }));

    expect(screen.getByRole('button', { name: 'First' })).toHaveFocus();
  });
});
