import type {
  CreatePageRequest as ApiCreatePageRequest,
  MovePageRequest as ApiMovePageRequest,
  PagedResponseOfTrashedPageResponse,
  PageResponse,
  PageTreeNodeResponse,
  TrashedPageResponse,
  UpdatePageRequest as ApiUpdatePageRequest,
} from '../api';
import { httpClient } from '../http/http-client';
import { notebookCodeHeaders } from '../notebooks/notebook-api';

export type PageKind = 'document' | 'folder';

export type PageDetail = Omit<PageResponse, 'kind'> & {
  kind: PageKind;
};

export type PageTreeNode = Omit<PageTreeNodeResponse, 'kind' | 'children'> & {
  kind: PageKind;
  children: PageTreeNode[];
};

export type TrashedPage = Omit<TrashedPageResponse, 'kind'> & {
  kind: PageKind;
};

export type TrashedPageList = Omit<
  PagedResponseOfTrashedPageResponse,
  'items' | 'totalPages'
> & {
  items: TrashedPage[];
  totalPages: number;
};

export type CreatePageRequest = Omit<ApiCreatePageRequest, 'kind'> & {
  kind?: PageKind;
};

export type UpdatePageRequest = ApiUpdatePageRequest;
export type MovePageRequest = ApiMovePageRequest;

export const pageApi = {
  tree(notebookId: string, code?: string | null, signal?: AbortSignal): Promise<PageTreeNode[]> {
    return httpClient.get<PageTreeNode[]>(`/api/notebooks/${notebookId}/tree`, {
      headers: notebookCodeHeaders(code),
      auth: 'optional',
      signal,
    });
  },

  get(id: string, code?: string | null, signal?: AbortSignal): Promise<PageDetail> {
    return httpClient.get<PageDetail>(`/api/pages/${id}`, {
      headers: notebookCodeHeaders(code),
      auth: 'optional',
      signal,
    });
  },

  getByUrl(
    userName: string,
    notebookSlug: string,
    pageSlug: string,
    code?: string | null,
    signal?: AbortSignal,
  ): Promise<PageDetail> {
    return httpClient.get<PageDetail>(
      `/api/notebooks/by-url/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}/pages/${encodeURIComponent(pageSlug)}`,
      {
        headers: notebookCodeHeaders(code),
        auth: 'optional',
        signal,
      },
    );
  },

  create(notebookId: string, body: CreatePageRequest): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/notebooks/${notebookId}/pages`, body);
  },

  update(id: string, body: UpdatePageRequest): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}`, body);
  },

  changeSlug(id: string, slug: string): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}/slug`, { slug });
  },

  move(id: string, body: MovePageRequest): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/pages/${id}/move`, body);
  },

  trash(id: string): Promise<void> {
    return httpClient.post<void>(`/api/pages/${id}/trash`);
  },

  listTrash(
    notebookId: string,
    page: number,
    pageSize: number,
    signal?: AbortSignal,
  ): Promise<TrashedPageList> {
    return httpClient.get<TrashedPageList>(`/api/notebooks/${notebookId}/pages/trash`, {
      params: { page, pageSize },
      signal,
    });
  },

  restore(id: string): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/pages/${id}/restore`);
  },

  delete(id: string): Promise<void> {
    return httpClient.delete<void>(`/api/pages/${id}`);
  },
};
