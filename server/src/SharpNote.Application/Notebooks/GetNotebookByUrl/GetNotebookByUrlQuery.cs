using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

public sealed record GetNotebookByUrlQuery(string UserName, string Slug, string? Code) : IQuery<Result<NotebookReadResponse>>;
