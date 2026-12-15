import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import { notebookApi, type NotebookInvitation } from '@core/notebooks/notebook-api';
import { ROLE_KEYS } from '@core/notebooks/notebook-roles';

export function NotebookInvitations({ userId }: { userId: string }) {
  const t = useTranslator();
  const queryClient = useQueryClient();
  const queryKey = ['notebooks', 'invitations', userId] as const;
  const invitationsQuery = useQuery({
    queryKey,
    queryFn: ({ signal }) => notebookApi.listInvitations(signal),
  });
  const acceptMutation = useMutation({
    mutationFn: ({ id, notebookId }: NotebookInvitation) =>
      notebookApi.acceptInvitation(notebookId, id),
    onSuccess: async () => {
      void queryClient.invalidateQueries({ queryKey: ['notes-search'] });
      await queryClient.invalidateQueries({ queryKey: ['notebooks', userId, true, 'shared'] });
    },
    onSettled: async () => {
      await queryClient.invalidateQueries({ queryKey });
    },
  });
  const declineMutation = useMutation({
    mutationFn: ({ id, notebookId }: NotebookInvitation) =>
      notebookApi.declineInvitation(notebookId, id),
    onSettled: async () => {
      await queryClient.invalidateQueries({ queryKey });
    },
  });

  const invitations = invitationsQuery.data ?? [];
  const busy = acceptMutation.isPending || declineMutation.isPending;
  const error = acceptMutation.error ?? declineMutation.error ?? invitationsQuery.error;
  if (invitations.length === 0 && error === null) {
    return null;
  }

  return (
    <section
      className="mt-4 rounded-2xl border border-line-strong/35 bg-card p-4"
      aria-labelledby="pending-invitations-heading"
    >
      <h2 id="pending-invitations-heading" className="text-base font-semibold text-ink">
        {t('notebooks.pendingInvitations')}
      </h2>
      {error && (
        <p className="mt-2 text-sm text-error" role="alert">
          {describeProblem(error, t).message}
        </p>
      )}
      {invitationsQuery.isError && (
        <button
          className="btn btn--text"
          type="button"
          onClick={() => void invitationsQuery.refetch()}
        >
          {t('notebooks.retry')}
        </button>
      )}
      {invitations.length > 0 && (
        <ul className="mt-2 flex flex-col gap-1">
          {invitations.map((invitation) => (
            <li
              key={invitation.id}
              className="flex flex-wrap items-center gap-3 rounded-xl bg-ink/4 px-3 py-2"
            >
              <div className="min-w-0 flex-1">
                <p className="truncate text-sm font-medium text-ink">{invitation.title}</p>
                <p className="truncate text-xs text-muted">
                  {t('notebooks.by', {
                    name: invitation.ownerDisplayName || invitation.ownerUserName,
                  })}
                </p>
              </div>
              <span className="rounded-full bg-primary/14 px-2 py-0.5 text-xs font-medium text-primary">
                {t(ROLE_KEYS[invitation.role])}
              </span>
              <div className="flex items-center gap-1.5">
                <button
                  className="btn btn--text"
                  type="button"
                  disabled={busy}
                  onClick={() => declineMutation.mutate(invitation)}
                >
                  {t(
                    declineMutation.isPending && declineMutation.variables.id === invitation.id
                      ? 'notebooks.decliningInvitation'
                      : 'notebooks.declineInvitation',
                  )}
                </button>
                <button
                  className="btn btn--tonal"
                  type="button"
                  disabled={busy}
                  onClick={() => acceptMutation.mutate(invitation)}
                >
                  {t(
                    acceptMutation.isPending && acceptMutation.variables.id === invitation.id
                      ? 'notebooks.acceptingInvitation'
                      : 'notebooks.acceptInvitation',
                  )}
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
