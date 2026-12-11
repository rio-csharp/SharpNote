import type {
  CreatePersonalAccessTokenRequest,
  CreatePersonalAccessTokenResponse,
  PersonalAccessTokenResponse,
} from '@core/api';
import { httpClient } from '@core/http/http-client';

const BASE_URL = '/api/tokens';

export type PersonalAccessTokenScope = 'read' | 'read_write';

export const tokenApi = {
  list(): Promise<PersonalAccessTokenResponse[]> {
    return httpClient.get<PersonalAccessTokenResponse[]>(BASE_URL);
  },

  create(body: CreatePersonalAccessTokenRequest): Promise<CreatePersonalAccessTokenResponse> {
    return httpClient.post<CreatePersonalAccessTokenResponse>(BASE_URL, body);
  },

  revoke(tokenId: string): Promise<void> {
    return httpClient.delete<void>(`${BASE_URL}/${tokenId}`);
  },
};
