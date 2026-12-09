using SharpNote.Application.Common;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Abstractions;

public interface ICurrentUserService
{
    Task<Result<User>> RequireAsync(CancellationToken cancellationToken);

    Task<Result<User?>> ResolveOptionalAsync(CancellationToken cancellationToken);
}
