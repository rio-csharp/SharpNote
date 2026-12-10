using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;

namespace SharpNote.Application.Common.Abstractions;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    void DiscardChanges();

    Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken);
}

public static class UnitOfWorkExtensions
{
    public static async Task<Result> TrySaveAsync(
        this IUnitOfWork unitOfWork,
        CancellationToken cancellationToken,
        Error? concurrencyError = null
    )
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (ConcurrencyConflictException)
        {
            return concurrencyError ?? CommonErrors.ConcurrencyConflict;
        }
    }
}
