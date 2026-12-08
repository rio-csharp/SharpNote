using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Notebooks.Shared;

internal static class RecipientAccounts
{
    public static Task<User?> FindAsync(IUserRepository users, string identifier, CancellationToken cancellationToken)
        => identifier.Contains('@')
            ? users.FindByEmailAsync(identifier, cancellationToken)
            : users.FindByUserNameAsync(identifier, cancellationToken);
}
