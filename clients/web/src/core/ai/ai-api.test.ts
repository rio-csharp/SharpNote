import { afterEach, describe, expect, it, vi } from 'vitest';
import { httpClient } from '@core/http/http-client';
import { streamAiChat } from './ai-api';

function sseResponse(chunks: string[]): Response {
  const encoder = new TextEncoder();
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) {
        controller.enqueue(encoder.encode(chunk));
      }
      controller.close();
    },
  });
  return new Response(stream, {
    status: 200,
    headers: { 'Content-Type': 'text/event-stream' },
  });
}

describe('streamAiChat', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('sends notebookId, sessionId, pageId, mode and parses compaction and trailing SSE events', async () => {
    const postStream = vi
      .spyOn(httpClient, 'postStream')
      .mockResolvedValue(
        sseResponse([
          'event: session.ready\ndata: {"sessionId":"s-1","title":"Chat"}\n\n',
          'event: text.delta\ndata: {"text":"Hello"}\n\n',
          'event: run.completed\ndata: {"sessionId":"s-1","inputTokens":42}',
        ]),
      );

    const events = [];
    for await (const event of streamAiChat({
      notebookId: 'nb-1',
      sessionId: 's-1',
      content: 'Hi',
      pageId: 'page-123',
      mode: 'write',
    })) {
      events.push(event);
    }

    expect(postStream).toHaveBeenCalledWith(
      '/api/ai/chat/stream',
      {
        notebookId: 'nb-1',
        content: 'Hi',
        sessionId: 's-1',
        pageId: 'page-123',
        mode: 'write',
      },
      { signal: undefined },
    );
    expect(events).toEqual([
      { type: 'session.ready', data: { sessionId: 's-1', title: 'Chat' } },
      { type: 'text.delta', data: { text: 'Hello' } },
      { type: 'run.completed', data: { sessionId: 's-1', inputTokens: 42 } },
    ]);
  });
});
