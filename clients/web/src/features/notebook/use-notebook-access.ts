import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { HttpError } from '@core/http/http-error';
import {
  accessCodeStorage,
  captureAccessCodeFromLocation,
  clearPendingAccessCode,
  extractHashAccessCode,
  normalizeAccessCode,
  peekPendingAccessCode,
  stripAccessCodeFromHash,
} from '@core/notebooks/access-code-storage';
import { notebookApi, type NotebookRead } from '@core/notebooks/notebook-api';
import { clearNotebookPageCache } from '@core/pages/page-cache';
import { evictNotebookCaches } from '@core/query/notebook-cache';

interface UseNotebookAccessOptions {
  userName: string;
  notebookSlug: string;
  userId: string | null;
  isAuthenticated: boolean;
}

export function useNotebookAccess({
  userName,
  notebookSlug,
  userId,
  isAuthenticated,
}: UseNotebookAccessOptions) {
  const navigate = useNavigate();
  const location = useLocation();
  const queryClient = useQueryClient();

  const [initialStoredCode] = useState<string | null>(() =>
    accessCodeStorage.get(userName, notebookSlug),
  );
  const [hasInitialCandidate] = useState<boolean>(
    () =>
      peekPendingAccessCode(userName, notebookSlug) !== null ||
      extractHashAccessCode(location.hash).code !== null,
  );
  const [accessCode, setAccessCode] = useState<string | null>(initialStoredCode);
  const [codeEpoch, setCodeEpoch] = useState(0);
  const pendingCandidateRef = useRef<string | null>(null);
  const accessCodeRef = useRef<string | null>(initialStoredCode);
  const processedHashRef = useRef<string | null>(null);

  const notebookQueryKey = useMemo(
    () => ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug, codeEpoch] as const,
    [userId, isAuthenticated, userName, notebookSlug, codeEpoch],
  );

  const notebookQuery = useQuery({
    queryKey: notebookQueryKey,
    queryFn: async ({ signal }) => {
      const hashCandidate = extractHashAccessCode(location.hash).code;
      if (hashCandidate !== null) {
        processedHashRef.current = location.hash;
      }
      const rawCandidate =
        pendingCandidateRef.current ??
        peekPendingAccessCode(userName, notebookSlug) ??
        hashCandidate;
      const candidate = rawCandidate ? normalizeAccessCode(rawCandidate) : null;
      const codeToTry = candidate ?? accessCodeRef.current;

      try {
        const result = await notebookApi.getByUrl(userName, notebookSlug, codeToTry, signal);
        if (candidate) {
          pendingCandidateRef.current = null;
          clearPendingAccessCode(userName, notebookSlug);
          if (result.accessKind === 'access-code') {
            accessCodeStorage.set(userName, notebookSlug, candidate);
            accessCodeRef.current = candidate;
            setAccessCode(candidate);
          }
        } else if (codeToTry && result.accessKind !== 'access-code') {
          accessCodeStorage.clear(userName, notebookSlug);
          accessCodeRef.current = null;
          setAccessCode(null);
        }
        return result;
      } catch (error) {
        if (signal.aborted || (error instanceof DOMException && error.name === 'AbortError')) {
          throw error;
        }
        const isExplicitRejection = error instanceof HttpError && error.status === 404;
        if (candidate && isExplicitRejection) {
          pendingCandidateRef.current = null;
          clearPendingAccessCode(userName, notebookSlug);
        }
        if (isExplicitRejection && !candidate && accessCodeRef.current) {
          accessCodeStorage.clear(userName, notebookSlug);
          accessCodeRef.current = null;
          setAccessCode(null);
        }
        throw error;
      }
    },
    retry: false,
    staleTime: (query) => (hasInitialCandidate && !query.state.data ? 0 : 5_000),
  });

  useEffect(() => {
    const { code } = extractHashAccessCode(location.hash);
    if (code === null) {
      captureAccessCodeFromLocation();
      return;
    }

    const normalized = normalizeAccessCode(code);
    captureAccessCodeFromLocation();
    const shouldRefetch = processedHashRef.current !== location.hash;
    processedHashRef.current = location.hash;
    const cleaned = stripAccessCodeFromHash(location.hash);
    const preservedState: unknown = location.state;
    void navigate(`${location.pathname}${location.search}${cleaned}`, {
      replace: true,
      state: preservedState,
    });

    if (normalized && shouldRefetch) {
      pendingCandidateRef.current = normalized;
      void queryClient.refetchQueries({
        queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
      });
    }
  }, [
    location.hash,
    location.pathname,
    location.search,
    location.state,
    navigate,
    queryClient,
    userId,
    isAuthenticated,
    userName,
    notebookSlug,
  ]);

  const handleUnlocked = useCallback(
    (code: string | null, unlockedNotebook: NotebookRead) => {
      if (code) {
        accessCodeStorage.set(userName, notebookSlug, code);
        accessCodeRef.current = code;
        setAccessCode(code);
      }
      const nextEpoch = codeEpoch + 1;
      setCodeEpoch(nextEpoch);
      queryClient.setQueryData(
        ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug, nextEpoch],
        unlockedNotebook,
      );
    },
    [codeEpoch, isAuthenticated, notebookSlug, queryClient, userId, userName],
  );

  const handleForgetCode = useCallback(
    (notebookId: string | null) => {
      accessCodeStorage.clear(userName, notebookSlug);
      accessCodeRef.current = null;
      setAccessCode(null);
      queryClient.removeQueries({ queryKey: notebookQueryKey });
      if (notebookId) {
        evictNotebookCaches(queryClient, notebookId);
      }
      setCodeEpoch((n) => n + 1);
    },
    [notebookQueryKey, notebookSlug, queryClient, userName],
  );

  const clearInvalidAccessCode = useCallback(
    (notebookId: string | null) => {
      accessCodeStorage.clear(userName, notebookSlug);
      accessCodeRef.current = null;
      setAccessCode(null);
      if (notebookId) {
        void clearNotebookPageCache(notebookId);
        queryClient.removeQueries({ queryKey: ['pages', notebookId] });
      }
      void queryClient.invalidateQueries({
        queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
      });
    },
    [isAuthenticated, notebookSlug, queryClient, userId, userName],
  );

  return {
    accessCode,
    accessCodeRef,
    codeEpoch,
    notebookQueryKey,
    notebookQuery,
    handleUnlocked,
    handleForgetCode,
    clearInvalidAccessCode,
  };
}
