using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.TrashPage;

public sealed class TrashPageCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IPageRepository pages,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<TrashPageCommand, Result>
{
    public async Task<Result> Handle(TrashPageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await PageAccessResolver.RequireWritePageAsync(
            currentUser,
            users,
            notebooks,
            pages,
            command.PageId,
            cancellationToken,
            lockForUpdate: true
        );
        if (!grant.IsSuccess)
        {
            return Result.Failure(grant.Error!);
        }

        var page = grant.Value!.Page;
        if (page.IsTrashed)
        {
            return Result.Success();
        }

        var activePages = await pages.ListActiveByNotebookAsync(page.NotebookId, cancellationToken);
        var childrenByParent = new Dictionary<Guid, List<Page>>();
        foreach (var candidate in activePages)
        {
            if (candidate.ParentId is { } parentId)
            {
                if (!childrenByParent.TryGetValue(parentId, out var list))
                {
                    list = [];
                    childrenByParent[parentId] = list;
                }

                list.Add(candidate);
            }
        }

        var trashedAtUtc = timeProvider.GetUtcNow();
        var visited = new HashSet<Guid>();
        var queue = new Queue<Page>();
        queue.Enqueue(page);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current.Id))
            {
                continue;
            }

            current.MoveToTrash(page.Id, trashedAtUtc);

            if (childrenByParent.TryGetValue(current.Id, out var children))
            {
                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }
}
