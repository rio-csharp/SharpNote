import type {
  ChangePageIconRequest,
  ChangePageSlugRequest,
  ChangePageTitleRequest,
  CreatePageRequest,
  MovePageRequest,
  PagedResponseOfTrashedPageResponse,
  PageResponse,
  PageTreeNodeResponse,
  TrashedPageResponse,
} from '../api';
import { httpClient } from '../http/http-client';
import { notebookCodeHeaders } from '../notebooks/notebook-api';

export type PageDetail = PageResponse;

export type PageTreeNode = Omit<PageTreeNodeResponse, 'children'> & {
  children: PageTreeNode[];
};

export type TrashedPage = TrashedPageResponse;

export type TrashedPageList = Omit<PagedResponseOfTrashedPageResponse, 'items' | 'totalPages'> & {
  items: TrashedPage[];
  totalPages: number;
};

export type {
  ChangePageIconRequest,
  ChangePageSlugRequest,
  ChangePageTitleRequest,
  CreatePageRequest,
  MovePageRequest,
};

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

  create(notebookId: string, body: CreatePageRequest): Promise<PageDetail> {
    return httpClient.post<PageDetail>(`/api/notebooks/${notebookId}/pages`, body);
  },

  changeTitle(id: string, title: string): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}/title`, { title } satisfies ChangePageTitleRequest);
  },

  changeIcon(id: string, icon: string | null): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}/icon`, { icon } satisfies ChangePageIconRequest);
  },

  changeSlug(id: string, slug: string): Promise<PageDetail> {
    return httpClient.put<PageDetail>(`/api/pages/${id}/slug`, { slug } satisfies ChangePageSlugRequest);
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

  delete(id: string, expectedTrashedAtUtc: string): Promise<void> {
    return httpClient.delete<void>(`/api/pages/${id}`, {
      params: { expectedTrashedAtUtc },
    });
  },
};
