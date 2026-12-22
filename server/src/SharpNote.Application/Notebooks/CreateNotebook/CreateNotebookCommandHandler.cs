using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.CreateNotebook;

public sealed class CreateNotebookCommandHandler(
    ICurrentUserService currentUser,
    INotebookRepository notebooks,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<CreateNotebookCommand, Result<NotebookResponse>>
{
    private const int MaxGeneratedSlugAttempts = 5;
    private const string TitleIndexName = "IX_Notebooks_OwnerId_LowerTitle";
    private const string SlugIndexName = "IX_Notebooks_OwnerId_Slug";

    public async Task<Result<NotebookResponse>> Handle(CreateNotebookCommand command, CancellationToken cancellationToken)
    {
        var owner = await currentUser.RequireAsync(cancellationToken);
        if (!owner.IsSuccess)
        {
            return owner.Error;
        }

        var ownerUser = owner.Value!;
        var title = NotebookInput.NormalizeTitle(command.Title);
        var description = NotebookInput.NormalizeDescription(command.Description);
        var icon = NotebookInput.NormalizeIcon(command.Icon);

        if (await notebooks.FindByTitleAsync(ownerUser.Id, title, cancellationToken) is { } titleConflict)
        {
            return titleConflict.IsTrashed ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
        }

        var hasCustomSlug = !string.IsNullOrWhiteSpace(command.Slug);
        if (hasCustomSlug)
        {
            var customSlug = NotebookInput.NormalizeSlug(command.Slug);
            if (await notebooks.FindBySlugAsync(ownerUser.Id, customSlug, cancellationToken) is { } slugConflict)
            {
                return slugConflict.IsTrashed ? NotebookErrors.SlugTakenInTrash : NotebookErrors.SlugTaken;
            }

            return (
                await TryCreateAsync(
                    ownerUser.Id,
                    ownerUser.UserName,
                    ownerUser.DisplayName,
                    title,
                    description,
                    icon,
                    customSlug,
                    cancellationToken
                )
            )!;
        }

        var baseSlug = NotebookSlug.GenerateFromTitle(title);
        var candidateSlug = baseSlug;

        for (var attempt = 0; attempt < MaxGeneratedSlugAttempts; attempt++)
        {
            if (attempt > 0 || await notebooks.SlugExistsAsync(ownerUser.Id, candidateSlug, cancellationToken))
            {
                candidateSlug = NotebookSlug.AppendRandomSuffix(baseSlug);
            }

            var result = await TryCreateAsync(
                ownerUser.Id,
                ownerUser.UserName,
                ownerUser.DisplayName,
                title,
                description,
                icon,
                candidateSlug,
                cancellationToken,
                retryOnSlugConflict: attempt < MaxGeneratedSlugAttempts - 1
            );

            if (result is not null)
            {
                return result;
            }
        }

        return NotebookErrors.SlugTaken;
    }

    private async Task<Result<NotebookResponse>?> TryCreateAsync(
        Guid ownerId,
        string ownerUserName,
        string ownerDisplayName,
        string title,
        string? description,
        string? icon,
        string slug,
        CancellationToken cancellationToken,
        bool retryOnSlugConflict = false
    )
    {
        var notebook = Notebook.Create(ownerId, title, description, icon, slug, timeProvider.GetUtcNow());
        notebooks.Add(notebook);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success(NotebookResponse.From(notebook, ownerUserName, ownerDisplayName));
        }
        catch (UniqueConstraintViolationException exception)
        {
            unitOfWork.DiscardChanges();
            if (exception.ConstraintName == TitleIndexName)
            {
                var existing = await notebooks.FindByTitleAsync(ownerId, title, cancellationToken);
                return existing?.IsTrashed == true ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
            }

            if (exception.ConstraintName == SlugIndexName)
            {
                if (retryOnSlugConflict)
                {
                    return null;
                }

                var existing = await notebooks.FindBySlugAsync(ownerId, slug, cancellationToken);
                return existing?.IsTrashed == true ? NotebookErrors.SlugTakenInTrash : NotebookErrors.SlugTaken;
            }

            if (await notebooks.FindByTitleAsync(ownerId, title, cancellationToken) is { } titleConflict)
            {
                return titleConflict.IsTrashed ? NotebookErrors.TitleTakenInTrash : NotebookErrors.TitleTaken;
            }

            if (retryOnSlugConflict)
            {
                return null;
            }

            if (await notebooks.FindBySlugAsync(ownerId, slug, cancellationToken) is { } slugConflict)
            {
                return slugConflict.IsTrashed ? NotebookErrors.SlugTakenInTrash : NotebookErrors.SlugTaken;
            }

            return CommonErrors.ConcurrencyConflict;
        }
    }
}
