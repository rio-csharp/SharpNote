using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed class CreateNotebookCommandHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreateNotebookCommand, Result<NotebookResponse>>
{
    public async Task<Result<NotebookResponse>> Handle(CreateNotebookCommand command, CancellationToken cancellationToken)
    {
        var owner = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!owner.IsSuccess)
        {
            return Result.Failure<NotebookResponse>(owner.Error!);
        }

        var visibility = NotebookVisibility.Private;
        if (command.Visibility is not null && !NotebookVisibilityNames.TryParse(command.Visibility, out visibility))
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.InvalidVisibility);
        }

        var slug = NotebookInput.NormalizeSlug(command.Slug);

        // The check spares a save most of the time; the unique index below is the real judge.
        if (await notebooks.SlugExistsAsync(owner.Value!.Id, slug, cancellationToken))
        {
            return Result.Failure<NotebookResponse>(NotebookErrors.SlugTaken);
        }

        var notebook = Notebook.Create(
            owner.Value.Id,
            NotebookInput.NormalizeTitle(command.Title),
            NotebookInput.NormalizeDescription(command.Description),
            slug,
            timeProvider.GetUtcNow(),
            visibility
        );

        notebooks.Add(notebook);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Another request took this slug between the check and the insert; nothing was written.
            return Result.Failure<NotebookResponse>(NotebookErrors.SlugTaken);
        }

        return Result.Success(NotebookResponse.From(notebook, owner.Value.UserName, owner.Value.DisplayName));
    }
}
