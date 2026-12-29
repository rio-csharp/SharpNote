import type {
  AiChatRequest,
  AiMessageResponse,
  AiRenameSessionRequest,
  AiSessionDetailResponse,
  AiSessionSummaryResponse,
} from '@core/api';
import { httpClient } from '@core/http/http-client';

export type { AiMessageResponse, AiSessionDetailResponse, AiSessionSummaryResponse };

export type AiMode = 'read' | 'write' | 'manage';

export type AiStreamEvent =
  | { type: 'session.ready'; data: { sessionId: string; title: string } }
  | { type: 'session.compacting'; data: { sessionId: string } }
  | {
      type: 'session.compacted';
      data: {
        previousSessionId: string;
        sessionId: string;
        title: string;
        message: AiMessageResponse;
      };
    }
  | { type: 'reasoning.delta'; data: { text: string } }
  | { type: 'text.delta'; data: { text: string } }
  | { type: 'tool.started'; data: { id: string; name: string; arguments?: string } }
  | { type: 'tool.finished'; data: { id: string; name: string; isError?: boolean } }
  | {
      type: 'run.completed';
      data: {
        sessionId?: string;
        inputTokens?: number;
        compactThresholdTokens?: number;
        limitReached?: boolean;
      } | null;
    }
  | { type: 'run.failed'; data: { message: string } };

export interface StreamAiChatOptions {
  notebookId: string;
  content: string;
  sessionId?: string | null;
  pageId?: string | null;
  mode?: AiMode;
  signal?: AbortSignal;
}

export const aiApi = {
  listSessions(notebookId: string, signal?: AbortSignal): Promise<AiSessionSummaryResponse[]> {
    return httpClient.get<AiSessionSummaryResponse[]>(
      `/api/notebooks/${encodeURIComponent(notebookId)}/ai/sessions`,
      { signal },
    );
  },

  getSession(sessionId: string, signal?: AbortSignal): Promise<AiSessionDetailResponse> {
    return httpClient.get<AiSessionDetailResponse>(
      `/api/ai/sessions/${encodeURIComponent(sessionId)}`,
      { signal },
    );
  },

  compactSession(
    notebookId: string,
    sessionId: string,
    signal?: AbortSignal,
  ): Promise<AiSessionDetailResponse> {
    return httpClient.post<AiSessionDetailResponse>(
      `/api/notebooks/${encodeURIComponent(notebookId)}/ai/sessions/${encodeURIComponent(sessionId)}/compact`,
      undefined,
      { signal },
    );
  },

  renameSession(
    sessionId: string,
    title: string,
    signal?: AbortSignal,
  ): Promise<AiSessionSummaryResponse> {
    const body: AiRenameSessionRequest = { title };
    return httpClient.put<AiSessionSummaryResponse>(
      `/api/ai/sessions/${encodeURIComponent(sessionId)}/title`,
      body,
      { signal },
    );
  },

  async deleteSession(sessionId: string, signal?: AbortSignal): Promise<void> {
    await httpClient.delete<void>(`/api/ai/sessions/${encodeURIComponent(sessionId)}`, { signal });
  },
};

function asRecord(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null ? (value as Record<string, unknown>) : null;
}

function readString(record: Record<string, unknown> | null, key: string): string {
  const value = record?.[key];
  return typeof value === 'string' ? value : '';
}

function parseSseEvent(raw: string): AiStreamEvent | null {
  const normalized = raw.replace(/\r\n/g, '\n').trim();
  if (!normalized) return null;

  let type: string | null = null;
  const dataLines: string[] = [];
  for (const line of normalized.split('\n')) {
    if (line.startsWith('event:')) {
      type = line.slice(6).trim();
    } else if (line.startsWith('data:')) {
      dataLines.push(line.slice(5).trimStart());
    }
  }

  if (!type || dataLines.length === 0) return null;
  const parsed: unknown = JSON.parse(dataLines.join('\n'));
  const record = asRecord(parsed);

  switch (type) {
    case 'session.ready':
      return {
        type,
        data: { sessionId: readString(record, 'sessionId'), title: readString(record, 'title') },
      };
    case 'session.compacting':
      return { type, data: { sessionId: readString(record, 'sessionId') } };
    case 'session.compacted': {
      const msgRecord = asRecord(record?.['message']);
      const message: AiMessageResponse = {
        id: readString(msgRecord, 'id'),
        sequence: typeof msgRecord?.['sequence'] === 'number' ? msgRecord['sequence'] : 1,
        role: readString(msgRecord, 'role') || 'user',
        kind: readString(msgRecord, 'kind') || 'compaction',
        content: readString(msgRecord, 'content'),
        reasoningContent:
          typeof msgRecord?.['reasoningContent'] === 'string'
            ? msgRecord['reasoningContent']
            : null,
        pageId: typeof msgRecord?.['pageId'] === 'string' ? msgRecord['pageId'] : null,
        toolNames: Array.isArray(msgRecord?.['toolNames'])
          ? msgRecord['toolNames'].filter((v): v is string => typeof v === 'string')
          : [],
        createdAtUtc: readString(msgRecord, 'createdAtUtc'),
      };
      return {
        type,
        data: {
          previousSessionId: readString(record, 'previousSessionId'),
          sessionId: readString(record, 'sessionId'),
          title: readString(record, 'title'),
          message,
        },
      };
    }
    case 'reasoning.delta':
      return { type, data: { text: readString(record, 'text') } };
    case 'text.delta':
      return { type, data: { text: readString(record, 'text') } };
    case 'tool.started':
      return {
        type,
        data: {
          id: readString(record, 'id'),
          name: readString(record, 'name'),
          ...(record && 'arguments' in record ? { arguments: readString(record, 'arguments') } : {}),
        },
      };
    case 'tool.finished':
      return {
        type,
        data: {
          id: readString(record, 'id'),
          name: readString(record, 'name'),
          ...(record && 'isError' in record ? { isError: Boolean(record['isError']) } : {}),
        },
      };
    case 'run.completed':
      return {
        type,
        data: record
          ? {
              ...(typeof record['sessionId'] === 'string' ? { sessionId: record['sessionId'] } : {}),
              ...(typeof record['inputTokens'] === 'number'
                ? { inputTokens: record['inputTokens'] }
                : {}),
              ...(typeof record['compactThresholdTokens'] === 'number'
                ? { compactThresholdTokens: record['compactThresholdTokens'] }
                : {}),
              ...(typeof record['limitReached'] === 'boolean'
                ? { limitReached: record['limitReached'] }
                : {}),
            }
          : null,
      };
    case 'run.failed':
      return { type, data: { message: readString(record, 'message') } };
    default:
      return null;
  }
}

export async function* streamAiChat(options: StreamAiChatOptions): AsyncGenerator<AiStreamEvent> {
  const { notebookId, content, sessionId = null, pageId = null, mode = 'read', signal } = options;
  const body: AiChatRequest = {
    notebookId,
    content,
    sessionId,
    pageId,
    mode,
  };
  const response = await httpClient.postStream('/api/ai/chat/stream', body, { signal });
  if (!response.body) {
    throw new Error('AI response body is empty.');
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  let completed = false;
  try {
    while (true) {
      const result = await reader.read();
      buffer += decoder.decode(result.value ?? new Uint8Array(), { stream: !result.done });
      const events = buffer.split(/\r?\n\r?\n/);
      buffer = events.pop() ?? '';
      for (const raw of events) {
        const parsed = parseSseEvent(raw);
        if (parsed) yield parsed;
      }
      if (result.done) {
        const trailing = parseSseEvent(buffer);
        if (trailing) yield trailing;
        completed = true;
        break;
      }
    }
  } finally {
    if (!completed) {
      await reader.cancel().catch(() => undefined);
    }
    reader.releaseLock();
  }
}
