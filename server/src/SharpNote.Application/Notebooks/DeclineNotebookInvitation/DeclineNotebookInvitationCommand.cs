using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.DeclineNotebookInvitation;

public sealed record DeclineNotebookInvitationCommand(Guid NotebookId, Guid InvitationId) : ICommand<Result>;
