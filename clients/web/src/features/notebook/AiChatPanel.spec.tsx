import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as aiApiModule from '@core/ai/ai-api';
import { AiChatPanel } from './AiChatPanel';

describe('AiChatPanel', () => {
  beforeEach(() => {
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([]);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('defaults to read mode, sends notebookId/pageId/mode, and handles auto-compaction into a new session', async () => {
    const user = userEvent.setup();
    const streamSpy = vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'session.ready', data: { sessionId: 's-1', title: 'Update' } };
      yield { type: 'session.compacting', data: { sessionId: 's-1' } };
      yield {
        type: 'session.compacted',
        data: {
          previousSessionId: 's-1',
          sessionId: 's-2',
          title: 'Update',
          message: {
            id: 'm-compact',
            sequence: 1,
            role: 'user',
            kind: 'compaction',
            content: 'Prior summary',
            pageId: null,
            toolNames: [],
            createdAtUtc: '2026-12-15T00:00:00Z',
          },
        },
      };
      yield { type: 'text.delta', data: { text: 'Done in new session.' } };
      yield { type: 'run.completed', data: { sessionId: 's-2', inputTokens: 120 } };
    });

    render(<AiChatPanel notebookId="nb-1" pageId="page-42" />);

    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());

    const modeButton = screen.getByRole('button', { name: 'AI permission mode' });
    expect(modeButton).toHaveTextContent('Read');
    await user.click(modeButton);
    await user.click(screen.getByRole('menuitemradio', { name: 'Write' }));

    await user.type(textarea, 'Update this page');
    await user.click(screen.getByRole('button', { name: 'Send' }));

    expect(await screen.findByText('Prior summary')).toBeInTheDocument();
    expect(await screen.findByText('Done in new session.')).toBeInTheDocument();
    expect(streamSpy).toHaveBeenCalledWith(
      expect.objectContaining({
        notebookId: 'nb-1',
        content: 'Update this page',
        pageId: 'page-42',
        mode: 'write',
      }),
    );
  });

  it('disables input when viewing a compacted archived session', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([
      {
        id: 's-old',
        notebookId: 'nb-1',
        title: 'Old Session',
        isCompacted: true,
        compactedFromSessionId: null,
        lastInputTokens: 70000,
        createdAtUtc: '2026-12-15T00:00:00Z',
        updatedAtUtc: '2026-12-15T00:00:00Z',
      },
    ]);
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({
      id: 's-old',
      notebookId: 'nb-1',
      title: 'Old Session',
      isCompacted: true,
      compactedFromSessionId: null,
      lastInputTokens: 70000,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
      messages: [
        {
          id: 'm-1',
          sequence: 1,
          role: 'user',
          kind: 'message',
          content: 'Archived question',
          pageId: null,
          toolNames: [],
          createdAtUtc: '2026-12-15T00:00:00Z',
        },
      ],
    });

    render(<AiChatPanel notebookId="nb-1" />);

    await waitFor(() =>
      expect(screen.getByLabelText('Ask SharpNote AI…')).not.toBeDisabled(),
    );
    await user.click(screen.getByRole('button', { name: 'Select AI session' }));
    await user.click(screen.getByRole('menuitemradio', { name: 'Old Session (Compacted)' }));

    expect(await screen.findByText('Archived question')).toBeInTheDocument();
    expect(screen.getByLabelText('Ask SharpNote AI…')).toBeDisabled();
  });

  it('sends with Enter and inserts a newline with Shift+Enter', async () => {
    const user = userEvent.setup();
    const streamSpy = vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'run.completed', data: null };
    });

    render(<AiChatPanel notebookId="nb-1" />);

    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());

    await user.type(textarea, 'line one{Shift>}{Enter}{/Shift}line two');
    expect(textarea).toHaveValue('line one\nline two');
    expect(streamSpy).not.toHaveBeenCalled();

    await user.type(textarea, '{Enter}');
    await waitFor(() =>
      expect(streamSpy).toHaveBeenCalledWith(
        expect.objectContaining({ notebookId: 'nb-1', content: 'line one\nline two' }),
      ),
    );
  });

  it('notifies workspace mutation only when non-readonly tools succeed', async () => {
    const user = userEvent.setup();
    const onWorkspaceMutated = vi.fn();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'tool.finished', data: { id: '1', name: 'export_page_markdown' } };
      yield { type: 'tool.finished', data: { id: '2', name: 'import_page_native', isError: true } };
      yield { type: 'tool.finished', data: { id: '3', name: 'import_page_native' } };
      yield { type: 'run.completed', data: null };
    });

    render(<AiChatPanel notebookId="nb-1" onWorkspaceMutated={onWorkspaceMutated} />);

    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, 'Update page{Enter}');

    await waitFor(() => expect(onWorkspaceMutated).toHaveBeenCalledTimes(1));
  });

  it('scrolls to the latest message when the panel becomes active', async () => {
    const scrollIntoView = vi.fn();
    Element.prototype.scrollIntoView = scrollIntoView;

    const { rerender } = render(<AiChatPanel notebookId="nb-1" active={false} />);
    await waitFor(() => expect(screen.getByLabelText('Ask SharpNote AI…')).not.toBeDisabled());
    expect(scrollIntoView).not.toHaveBeenCalled();

    rerender(<AiChatPanel notebookId="nb-1" active={true} />);
    await waitFor(() => expect(scrollIntoView).toHaveBeenCalled());
  });
});
