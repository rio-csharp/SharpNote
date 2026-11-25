using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.GetPublicNotebook;

public sealed record GetPublicNotebookQuery(string UserName, string Slug) : IQuery<Result<NotebookResponse>>;
