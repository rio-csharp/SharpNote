namespace SharpNote.Application.Pages.Abstractions;

public interface IPageSlugAllocator
{
    Task<string> AllocateAsync(Guid notebookId, string title, CancellationToken cancellationToken);
}
