using SharpNote.Application.Auth.Shared;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Abstractions;

/// <remarks>
/// <see cref="IssueAsync"/> and <see cref="RotateAsync"/> only stage the refresh token: the caller must commit the unit of work.
/// </remarks>
public interface IAuthSessionIssuer
{
    Task<AuthSessionResponse> IssueAsync(User user, CancellationToken cancellationToken);

    Task<AuthSessionResponse> RotateAsync(User user, Guid familyId, CancellationToken cancellationToken);
}
