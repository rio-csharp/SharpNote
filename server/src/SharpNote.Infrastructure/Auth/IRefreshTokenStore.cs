namespace SharpNote.Infrastructure.Auth;

internal interface IExpiredRefreshTokenCleaner
{
    Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken);
}
