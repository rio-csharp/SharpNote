import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { CopyTitleButton } from './CopyTitleButton';

describe('CopyTitleButton', () => {
  const originalClipboard = navigator.clipboard;

  afterEach(() => {
    vi.restoreAllMocks();
    resetI18nStoreForTest();
    Object.defineProperty(navigator, 'clipboard', {
      value: originalClipboard,
      configurable: true,
    });
  });

  it('does not report success when navigator.clipboard is unavailable', async () => {
    const user = userEvent.setup();
    Object.defineProperty(navigator, 'clipboard', {
      value: undefined,
      configurable: true,
    });

    render(<CopyTitleButton title="Architecture Notes" />);
    const button = screen.getByRole('button', { name: /Architecture Notes/ });
    await user.click(button);

    expect(screen.queryByRole('button', { name: 'Title copied' })).not.toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Could not copy title');
  });

  it('copies title when clipboard is available and resets feedback when title changes', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText },
      configurable: true,
    });

    const { rerender } = render(<CopyTitleButton title="Page One" />);
    await user.click(screen.getByRole('button', { name: /Page One/ }));

    expect(writeText).toHaveBeenCalledWith('Page One');
    expect(screen.getByRole('button', { name: 'Title copied' })).toBeInTheDocument();

    rerender(<CopyTitleButton title="Page Two" />);
    expect(screen.queryByRole('button', { name: 'Title copied' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Page Two/ })).toBeInTheDocument();
  });
});
