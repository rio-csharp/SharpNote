using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.ListNotebookInvitations;

public sealed record ListNotebookInvitationsQuery : IQuery<Result<IReadOnlyList<NotebookInvitationResponse>>>;
