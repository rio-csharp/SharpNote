using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.Abstractions;

public interface IPersonalAccessTokenRepository
{
    void Add(PersonalAccessToken token);

    Task AcquireUserLockAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PersonalAccessToken>> ListActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<int> CountActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<bool> DeleteByIdForUserAsync(Guid tokenId, Guid userId, CancellationToken cancellationToken);
}
