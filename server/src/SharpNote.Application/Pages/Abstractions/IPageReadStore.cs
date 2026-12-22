using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Abstractions;

public sealed record PageTreeItem(Guid Id, Guid? ParentId, string Title, string? Icon, string Slug);

public interface IPageReadStore
{
    Task<Page?> FindByIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<Page?> FindBySlugAsync(Guid notebookId, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<PageTreeItem>> ListTreeItemsAsync(Guid notebookId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TrashedPageResponse>> ListTrashRootsAsync(Guid notebookId, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountTrashRootsAsync(Guid notebookId, CancellationToken cancellationToken);
}
