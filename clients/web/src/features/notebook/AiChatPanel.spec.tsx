import { render, renderHook, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as aiApiModule from '@core/ai/ai-api';
import { HttpError } from '@core/http/http-error';
import { AiChatPanel } from './AiChatPanel';
import { useAiChat } from './use-ai-chat';

describe('AiChatPanel', () => {
  beforeEach(() => {
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([]);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('restores unsent text instead of showing a message rejected by a busy session', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(() => {
      throw new HttpError(409, 'Conflict', '/api/ai/chat/stream', { code: 'ai_session_busy' });
    });
    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).toBeEnabled());
    await user.type(textarea, 'Keep this draft');
    await user.click(screen.getByRole('button', { name: 'Send' }));
    expect(await screen.findByText(/This chat is busy/)).toBeInTheDocument();
    expect(textarea).toHaveValue('Keep this draft');
    expect(screen.queryByText('Keep this draft', { selector: ':not(textarea)' })).toBeNull();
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
            reasoningContent: null,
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

    expect(await screen.findByText('Done in new session.')).toBeInTheDocument();
    const compactionSummary = screen.getByText('Compacted context from previous session');
    expect(screen.getByText('Prior summary')).not.toBeVisible();

    await user.click(compactionSummary);
    expect(screen.getByText('Prior summary')).toBeVisible();

    expect(streamSpy).toHaveBeenCalledWith(
      expect.objectContaining({
        notebookId: 'nb-1',
        content: 'Update this page',
        pageId: 'page-42',
        mode: 'write',
      }),
    );
  });

  it('collapses compacted context by default after manual compaction and toggles on click', async () => {
    const user = userEvent.setup();
    const initialSession = {
      id: 's-1',
      notebookId: 'nb-1',
      title: 'Long Session',
      isCompacted: false,
      compactedFromSessionId: null,
      lastInputTokens: 5000,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
    };
    const compactedSession = {
      id: 's-2',
      notebookId: 'nb-1',
      title: 'Long Session',
      isCompacted: false,
      compactedFromSessionId: 's-1',
      lastInputTokens: 200,
      createdAtUtc: '2026-12-15T00:05:00Z',
      updatedAtUtc: '2026-12-15T00:05:00Z',
    };
    let currentSessions: aiApiModule.AiSessionSummaryResponse[] = [initialSession];
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockImplementation(() =>
      Promise.resolve(currentSessions),
    );
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({
      ...initialSession,
      messages: [
        {
          id: 'm-1',
          sequence: 1,
          role: 'user',
          kind: 'message',
          content: 'Original prompt',
          reasoningContent: null,
          pageId: null,
          toolNames: [],
          createdAtUtc: '2026-12-15T00:00:00Z',
        },
      ],
    });
    vi.spyOn(aiApiModule.aiApi, 'compactSession').mockImplementation(() => {
      currentSessions = [compactedSession, { ...initialSession, isCompacted: true }];
      return Promise.resolve({
        ...compactedSession,
        messages: [
          {
            id: 'm-compact',
            sequence: 1,
            role: 'user',
            kind: 'compaction',
            content: 'Compacted summary body',
            reasoningContent: null,
            pageId: null,
            toolNames: [],
            createdAtUtc: '2026-12-15T00:05:00Z',
          },
        ],
      });
    });

    render(<AiChatPanel notebookId="nb-1" />);

    expect(await screen.findByText('Original prompt')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Compact' }));

    const summary = await screen.findByText('Compacted context from previous session');
    expect(screen.getByText('Compacted summary body')).not.toBeVisible();

    await user.click(summary);
    expect(screen.getByText('Compacted summary body')).toBeVisible();

    await user.click(summary);
    expect(screen.getByText('Compacted summary body')).not.toBeVisible();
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
          reasoningContent: null,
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

  it('loads Markdown on activation without waiting for the session list', async () => {
    let finish!: () => void;
    const sessions = new Promise<aiApiModule.AiSessionSummaryResponse[]>((resolve) => {
      finish = () => resolve([]);
    });
    const list = vi.spyOn(aiApiModule.aiApi, 'listSessions').mockReturnValue(sessions);
    const { result, rerender } = renderHook((active) => useAiChat({ notebookId: 'nb-1', active }), {
      initialProps: false,
    });
    expect(result.current.AiMarkdown).toBeUndefined();
    rerender(true);
    await waitFor(() => expect(result.current.AiMarkdown).toBeDefined());
    expect(result.current.loadingSessions).toBe(true);
    expect(list).toHaveBeenCalledOnce();
    finish();
    await waitFor(() => expect(result.current.loadingSessions).toBe(false));
  });

  it('renders the completed reply with Markdown and math after opening an empty chat', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'text.delta', data: { text: '**Answer**: ' } };
      yield { type: 'text.delta', data: { text: '$x^2$' } };
      yield { type: 'run.completed', data: null };
    });

    const { container } = render(<AiChatPanel notebookId="nb-1" />);
    const input = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(input).not.toBeDisabled());
    await user.type(input, '**Question**{Enter}');
    expect(screen.getByText('**Question**')).toBeInTheDocument();
    expect((await screen.findByText('Answer')).tagName).toBe('STRONG');
    expect(container.querySelector('.katex annotation')).toHaveTextContent('x^2');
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

  it('validates and renames the active session inline, displaying server errors', async () => {
    const user = userEvent.setup();
    const session = {
      id: 's-1',
      notebookId: 'nb-1',
      title: 'Initial Title',
      isCompacted: false,
      compactedFromSessionId: null,
      lastInputTokens: 10,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
    };
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([session]);
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({ ...session, messages: [] });
    const renameSpy = vi
      .spyOn(aiApiModule.aiApi, 'renameSession')
      .mockRejectedValueOnce(
        new HttpError(400, 'Bad Request', '/api/ai/sessions/s-1/title', {
          code: 'ai_session_title_invalid',
        }),
      )
      .mockResolvedValueOnce({ ...session, title: 'Renamed Title' });

    render(<AiChatPanel notebookId="nb-1" />);

    const renameButton = screen.getByRole('button', { name: 'Rename' });
    await waitFor(() => expect(renameButton).not.toBeDisabled());
    await user.click(renameButton);

    const input = screen.getByLabelText('Session title');
    await user.clear(input);
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Session title cannot be empty.');
    expect(renameSpy).not.toHaveBeenCalled();

    await user.type(input, 'Server Rejected');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Session title must be between 1 and 120 characters.',
    );

    await user.clear(input);
    await user.type(input, 'Renamed Title');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Select AI session' })).toHaveTextContent(
        'Renamed Title',
      ),
    );
  });

  it('requires confirmation before deleting a session and clears the view', async () => {
    const user = userEvent.setup();
    const session = {
      id: 's-1',
      notebookId: 'nb-1',
      title: 'To Delete',
      isCompacted: false,
      compactedFromSessionId: null,
      lastInputTokens: 10,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
    };
    const listSpy = vi
      .spyOn(aiApiModule.aiApi, 'listSessions')
      .mockResolvedValueOnce([session])
      .mockResolvedValueOnce([]);
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({ ...session, messages: [] });
    const deleteSpy = vi.spyOn(aiApiModule.aiApi, 'deleteSession').mockResolvedValue(undefined);

    render(<AiChatPanel notebookId="nb-1" />);

    const deleteButton = screen.getByRole('button', { name: 'Delete' });
    await waitFor(() => expect(deleteButton).not.toBeDisabled());
    await user.click(deleteButton);

    const dialog = screen.getByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(deleteSpy).not.toHaveBeenCalled();

    await user.click(deleteButton);
    const confirmDialog = screen.getByRole('dialog');
    await user.click(within(confirmDialog).getByRole('button', { name: 'Delete' }));

    await waitFor(() => expect(deleteSpy).toHaveBeenCalledWith('s-1'));
    await waitFor(() => expect(listSpy).toHaveBeenCalledTimes(2));
    expect(screen.getByRole('button', { name: 'Select AI session' })).toHaveTextContent('New');
  });

  it('renders iteration-limit continuation notice without showing an error alert', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'session.ready', data: { sessionId: 's-1', title: 'Long task' } };
      yield {
        type: 'text.delta',
        data: { text: 'Reached the tool step limit. Send a message to continue.' },
      };
      yield { type: 'run.completed', data: { sessionId: 's-1', limitReached: true } };
    });

    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, 'Keep going{Enter}');

    expect(
      await screen.findByText('Reached the tool step limit. Send a message to continue.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('does not render an empty assistant bubble when limitReached arrives without prior text', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'session.ready', data: { sessionId: 's-1', title: 'Tool only' } };
      yield { type: 'tool.started', data: { id: 'call-1', name: 'get_page', arguments: '{}' } };
      yield { type: 'tool.finished', data: { id: 'call-1', name: 'get_page', isError: false } };
      yield { type: 'run.completed', data: { sessionId: 's-1', limitReached: true } };
    });

    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, 'Run tools{Enter}');

    const notice = await screen.findByText(
      'Reached the maximum number of tool steps for this turn. Send another message to continue.',
    );
    const userBubble = screen.getByText('Run tools');
    const listContainer = userBubble.parentElement!;
    const renderedBubbles = Array.from(listContainer.children).slice(0, -1);
    expect(renderedBubbles).toHaveLength(2);
    expect(renderedBubbles[0]).toBe(userBubble);
    expect(renderedBubbles[1]).toContainElement(notice);
  });

  it('flushes buffered assistant text before cleanup when the stream fails', async () => {
    const user = userEvent.setup();
    vi.spyOn(window, 'requestAnimationFrame').mockImplementation(() => 1);
    vi.spyOn(window, 'cancelAnimationFrame').mockImplementation(() => undefined);
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'text.delta', data: { text: 'Partial answer' } };
      throw new Error('Network dropped');
    });

    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, 'Ask something{Enter}');

    expect(await screen.findByRole('alert')).toHaveTextContent('Network dropped');
    expect(screen.getByText('Ask something')).toHaveTextContent(/^Ask something$/);
    expect(screen.getByText('Partial answer')).toBeInTheDocument();
  });

  it('renders streamed and persisted reasoning inside a collapsible thought process block', async () => {
    const user = userEvent.setup();
    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      await Promise.resolve();
      yield { type: 'session.ready', data: { sessionId: 's-1', title: 'Math' } };
      yield { type: 'reasoning.delta', data: { text: 'Compare 9.90 and 9.11.' } };
      yield { type: 'text.delta', data: { text: '9.9 is larger.' } };
      yield { type: 'run.completed', data: { sessionId: 's-1', inputTokens: 50 } };
    });

    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, '9.11 or 9.9?{Enter}');

    expect(await screen.findByText('9.9 is larger.')).toBeInTheDocument();
    const summary = screen.getByText('Thought process');
    expect(screen.getByText('Compare 9.90 and 9.11.')).not.toBeVisible();

    await user.click(summary);
    expect(screen.getByText('Compare 9.90 and 9.11.')).toBeVisible();
  });

  it('merges consecutive assistant messages with reasoning when loading history', async () => {
    const session = {
      id: 's-merged',
      notebookId: 'nb-1',
      title: 'Tool loop history',
      isCompacted: false,
      compactedFromSessionId: null,
      lastInputTokens: 42,
      createdAtUtc: '2026-12-15T00:00:00Z',
      updatedAtUtc: '2026-12-15T00:00:00Z',
    };
    vi.spyOn(aiApiModule.aiApi, 'listSessions').mockResolvedValue([session]);
    vi.spyOn(aiApiModule.aiApi, 'getSession').mockResolvedValue({
      ...session,
      messages: [
        {
          id: 'm-1',
          sequence: 1,
          role: 'user',
          kind: 'message',
          content: 'Check page',
          reasoningContent: null,
          pageId: null,
          toolNames: [],
          createdAtUtc: '2026-12-15T00:00:00Z',
        },
        {
          id: 'm-2',
          sequence: 2,
          role: 'assistant',
          kind: 'message',
          content: '',
          reasoningContent: 'Step 1: call tool',
          pageId: null,
          toolNames: ['get_page'],
          createdAtUtc: '2026-12-15T00:00:01Z',
        },
        {
          id: 'm-3',
          sequence: 3,
          role: 'assistant',
          kind: 'message',
          content: 'Final answer',
          reasoningContent: 'Step 2: summarize',
          pageId: null,
          toolNames: [],
          createdAtUtc: '2026-12-15T00:00:02Z',
        },
      ],
    });

    render(<AiChatPanel notebookId="nb-1" />);

    expect(await screen.findByText('Final answer')).toBeInTheDocument();
    expect(screen.getAllByText('Thought process')).toHaveLength(1);
    expect(screen.getByText(/Step 1: call tool[\s\S]*Step 2: summarize/)).toBeInTheDocument();
  });

  it('does not render duplicate Thinking status lines while reasoning is streaming', async () => {
    const user = userEvent.setup();
    let releaseStream!: () => void;
    const hold = new Promise<void>((resolve) => {
      releaseStream = resolve;
    });

    vi.spyOn(aiApiModule, 'streamAiChat').mockImplementation(async function* () {
      yield { type: 'session.ready', data: { sessionId: 's-think', title: 'Thinking' } };
      yield { type: 'reasoning.delta', data: { text: 'Analyzing the request...' } };
      await hold;
      yield { type: 'text.delta', data: { text: 'Done!' } };
      yield { type: 'run.completed', data: { sessionId: 's-think' } };
    });

    render(<AiChatPanel notebookId="nb-1" />);
    const textarea = screen.getByLabelText('Ask SharpNote AI…');
    await waitFor(() => expect(textarea).not.toBeDisabled());
    await user.type(textarea, 'Think hard{Enter}');

    await waitFor(() => {
      expect(screen.getByText('Analyzing the request...')).toBeInTheDocument();
    });
    expect(screen.getAllByText('Thinking…')).toHaveLength(1);

    releaseStream();
    expect(await screen.findByText('Done!')).toBeInTheDocument();
  });
});
