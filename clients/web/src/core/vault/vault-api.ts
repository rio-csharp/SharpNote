import type { VaultPassphraseRequest, VaultStatusResponse } from '@core/api';
import { httpClient } from '@core/http/http-client';

export const vaultApi = {
  status(): Promise<VaultStatusResponse> {
    return httpClient.get<VaultStatusResponse>('/api/vault/status');
  },

  setup(passphrase: string): Promise<VaultStatusResponse> {
    const body: VaultPassphraseRequest = { passphrase };
    return httpClient.post<VaultStatusResponse>('/api/vault/setup', body);
  },

  unlock(passphrase: string): Promise<VaultStatusResponse> {
    const body: VaultPassphraseRequest = { passphrase };
    return httpClient.post<VaultStatusResponse>('/api/vault/unlock', body);
  },

  lock(): Promise<VaultStatusResponse> {
    return httpClient.post<VaultStatusResponse>('/api/vault/lock');
  },

  reset(): Promise<void> {
    return httpClient.delete<void>('/api/vault');
  },
};
