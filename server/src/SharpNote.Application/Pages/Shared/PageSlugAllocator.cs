using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Shared;

internal sealed class PageSlugAllocator(IPageRepository pages) : IPageSlugAllocator
{
    public async Task<string> AllocateAsync(Guid notebookId, string title, CancellationToken cancellationToken)
    {
        var baseSlug = PageSlug.FromTitle(title);
        if (!await pages.SlugExistsAsync(notebookId, baseSlug, cancellationToken))
        {
            return baseSlug;
        }

        var existing = (
            await pages.ListSlugsStartingWithAsync(notebookId, PageSlug.SuffixSearchPrefix(baseSlug), cancellationToken)
        ).ToHashSet(StringComparer.Ordinal);

        for (var suffix = 2; suffix < int.MaxValue; suffix++)
        {
            var candidate = PageSlug.WithSuffix(baseSlug, suffix);
            if (!existing.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Unable to allocate a unique page slug.");
    }
}
