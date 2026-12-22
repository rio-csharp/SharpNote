import type {
  CreateNotebookRequest as ApiCreateNotebookRequest,
  NotebookAccessCodeResponse,
  NotebookAccessCodeStatusResponse,
  NotebookReadResponse,
  NotebookResponse,
  NotebookShareResponse,
  NotebookSummaryResponse,
  PagedResponseOfNotebookSummaryResponse,
  SetNotebookPinRequest,
  ShareNotebookRequest,
  UpdateNotebookRequest as ApiUpdateNotebookRequest,
} from '../api';
import { httpClient } from '../http/http-client';
import { normalizeAccessCode } from './access-code-storage';

const BASE_URL = '/api/notebooks';
export const NOTEBOOK_ACCESS_CODE_HEADER = 'X-Notebook-Code';

export function notebookCodeHeaders(code?: string | null): Record<string, string> | undefined {
  const canonical = normalizeAccessCode(code);
  return canonical ? { [NOTEBOOK_ACCESS_CODE_HEADER]: canonical } : undefined;
}

export type NotebookVisibility = 'private' | 'public';
export type NotebookAccessKind = 'owner' | 'public' | 'shared' | 'access-code';

export type NotebookSummary = Omit<NotebookSummaryResponse, 'visibility'> & {
  visibility: NotebookVisibility;
};

export type Notebook = Omit<NotebookResponse, 'visibility'> & {
  visibility: NotebookVisibility;
};

export type NotebookRead = Omit<NotebookReadResponse, 'visibility' | 'accessKind'> & {
  visibility: NotebookVisibility;
  accessKind: NotebookAccessKind;
};

export type NotebookShare = NotebookShareResponse;
export type AccessCodeStatus = NotebookAccessCodeStatusResponse;
export type AccessCodeIssued = NotebookAccessCodeResponse;

export type NotebookPage = Omit<
  PagedResponseOfNotebookSummaryResponse,
  'items' | 'totalPages'
> & {
  items: NotebookSummary[];
  totalPages: number;
};

export type CreateNotebookRequest = ApiCreateNotebookRequest;
export type UpdateNotebookRequest = ApiUpdateNotebookRequest;

export type NotebookScope = 'mine' | 'shared' | 'public' | 'trash';

export interface ListOptions {
  search: string;
  page: number;
  pageSize: number;
}

const SCOPE_PATHS: Readonly<Record<NotebookScope, string>> = {
  mine: BASE_URL,
  shared: `${BASE_URL}/shared`,
  public: `${BASE_URL}/public`,
  trash: `${BASE_URL}/trash`,
};

export const notebookApi = {
  list(scope: NotebookScope, options: ListOptions, signal?: AbortSignal): Promise<NotebookPage> {
    return httpClient.get<NotebookPage>(SCOPE_PATHS[scope], {
      params: {
        page: options.page,
        pageSize: options.pageSize,
        search: options.search || undefined,
      },
      auth: scope === 'public' ? 'none' : 'required',
      signal,
    });
  },

  leaveShared(notebookId: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${notebookId}/shares/leave`);
  },

  get(id: string, signal?: AbortSignal): Promise<Notebook> {
    return httpClient.get<Notebook>(`${BASE_URL}/${id}`, { signal });
  },

  getByUrl(
    userName: string,
    slug: string,
    code?: string | null,
    signal?: AbortSignal,
  ): Promise<NotebookRead> {
    return httpClient.get<NotebookRead>(
      `${BASE_URL}/by-url/${encodeURIComponent(userName)}/${encodeURIComponent(slug)}`,
      {
        headers: notebookCodeHeaders(code),
        auth: 'optional',
        signal,
      },
    );
  },

  create(body: CreateNotebookRequest): Promise<Notebook> {
    return httpClient.post<Notebook>(BASE_URL, body);
  },

  update(id: string, body: UpdateNotebookRequest): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}`, body);
  },

  changeVisibility(id: string, visibility: NotebookVisibility): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}/visibility`, { visibility });
  },

  setPin(id: string, isPinned: boolean): Promise<void> {
    const body: SetNotebookPinRequest = { isPinned };
    return httpClient.put<void>(`${BASE_URL}/${id}/pin`, body);
  },

  trash(id: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${id}/trash`);
  },

  restore(id: string): Promise<Notebook> {
    return httpClient.post<Notebook>(`${BASE_URL}/${id}/restore`);
  },

  delete(id: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/${id}`);
  },

  rename(id: string, slug: string): Promise<Notebook> {
    return httpClient.put<Notebook>(`${BASE_URL}/${id}/slug`, { slug });
  },

  listShares(id: string, signal?: AbortSignal): Promise<NotebookShare[]> {
    return httpClient.get<NotebookShare[]>(`${BASE_URL}/${id}/shares`, { signal });
  },

  share(id: string, recipient: string): Promise<NotebookShare> {
    const body: ShareNotebookRequest = { recipient };
    return httpClient.post<NotebookShare>(`${BASE_URL}/${id}/shares`, body);
  },

  revokeShare(id: string, recipient: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/${id}/shares/revoke`, { recipient });
  },

  accessCodeStatus(id: string, signal?: AbortSignal): Promise<AccessCodeStatus> {
    return httpClient.get<AccessCodeStatus>(`${BASE_URL}/${id}/access-code`, { signal });
  },

  issueAccessCode(id: string): Promise<AccessCodeIssued> {
    return httpClient.post<AccessCodeIssued>(`${BASE_URL}/${id}/access-code`);
  },

  disableAccessCode(id: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/${id}/access-code`);
  },
};
