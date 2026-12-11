using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.Abstractions;

public interface IPersonalAccessTokenRepository
{
    void Add(PersonalAccessToken token);

    Task<PersonalAccessToken?> FindByIdForUserAsync(Guid tokenId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PersonalAccessToken>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> CountActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}
