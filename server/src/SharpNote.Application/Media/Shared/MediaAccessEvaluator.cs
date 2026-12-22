using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Media.Shared;

public interface IMediaAccessEvaluator
{
    Task<bool> CanReadAsync(
        MediaAsset asset,
        User? user,
        string? accessCode,
        CancellationToken cancellationToken,
        IDictionary<Guid, Notebook?>? notebookCache = null
    );
}

internal sealed class MediaAccessEvaluator(INotebookReadStore notebooks, INotebookReadAccessEvaluator readAccessEvaluator)
    : IMediaAccessEvaluator
{
    public async Task<bool> CanReadAsync(
        MediaAsset asset,
        User? user,
        string? accessCode,
        CancellationToken cancellationToken,
        IDictionary<Guid, Notebook?>? notebookCache = null
    )
    {
        if (asset.NotebookId is not { } notebookId)
        {
            return user is not null && asset.OwnerUserId == user.Id;
        }

        Notebook? notebook;
        if (notebookCache is not null && notebookCache.TryGetValue(notebookId, out var cached))
        {
            notebook = cached;
        }
        else
        {
            notebook = await notebooks.FindByIdAsync(notebookId, cancellationToken);
            if (notebookCache is not null)
            {
                notebookCache[notebookId] = notebook;
            }
        }

        if (notebook is null)
        {
            return false;
        }

        var access = await readAccessEvaluator.EvaluateAsync(user, notebook, accessCode, cancellationToken);
        return access is not null;
    }
}
