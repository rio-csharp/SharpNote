using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.CreatePage;

public sealed record CreatePageCommand(Guid NotebookId, string Title, Guid? ParentId, string? Icon, string? Slug, Guid? AfterPageId)
    : ICommand<Result<PageResponse>>;
