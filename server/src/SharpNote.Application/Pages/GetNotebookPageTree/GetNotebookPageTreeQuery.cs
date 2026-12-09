using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.GetNotebookPageTree;

public sealed record GetNotebookPageTreeQuery(Guid NotebookId, string? Code = null) : IQuery<Result<IReadOnlyList<PageTreeNodeResponse>>>;
