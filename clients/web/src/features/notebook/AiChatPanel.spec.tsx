import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import * as aiApi from '@core/ai/ai-api';
import { AiChatPanel } from './AiChatPanel';

describe('AiChatPanel', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to read mode, allows switching modes, and renders streamed response and tool status', async () => {
    const user = userEvent.setup();
    const streamSpy = vi.spyOn(aiApi, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'tool.started', data: { id: '1', name: 'search_notes' } };
      yield { type: 'tool.finished', data: { id: '1', name: 'search_notes', isError: false } };
      yield { type: 'text.delta', data: { text: 'Found ' } };
      yield { type: 'text.delta', data: { text: '2 notes.' } };
      yield { type: 'run.completed', data: null };
    });

    render(<AiChatPanel pageId="page-42" />);

    expect(screen.getByRole('radio', { name: 'Read' })).toHaveAttribute('aria-checked', 'true');
    await user.click(screen.getByRole('radio', { name: 'Write' }));
    expect(screen.getByRole('radio', { name: 'Write' })).toHaveAttribute('aria-checked', 'true');

    await user.type(screen.getByLabelText('Ask SharpNote AI…'), 'Update this page');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    expect(await screen.findByText('Found 2 notes.')).toBeInTheDocument();
    expect(streamSpy).toHaveBeenCalledWith(
      [{ role: 'user', content: 'Update this page' }],
      expect.objectContaining({ pageId: 'page-42', mode: 'write' }),
    );
  });

  it('shows error alert and removes empty assistant placeholder on run.failed', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApi, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'run.failed', data: { message: 'AI failed' } };
    });

    render(<AiChatPanel />);

    await user.type(screen.getByLabelText('Ask SharpNote AI…'), 'Hello');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('AI failed');
    await waitFor(() => expect(screen.queryByText('…')).not.toBeInTheDocument());
  });
});
