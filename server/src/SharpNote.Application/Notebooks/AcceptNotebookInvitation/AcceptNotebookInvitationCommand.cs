using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.AcceptNotebookInvitation;

public sealed record AcceptNotebookInvitationCommand(Guid NotebookId, Guid InvitationId) : ICommand<Result>;
