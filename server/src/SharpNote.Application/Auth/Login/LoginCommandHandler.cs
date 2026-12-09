using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Login;

public sealed class LoginCommandHandler(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IAuthSessionIssuer sessionIssuer
) : ICommandHandler<LoginCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var identifier = AuthInput.NormalizeIdentifier(command.Identifier);

        var user = await FindUserAsync(identifier, cancellationToken);
        if (user is null)
        {
            passwordHasher.VerifyDummy(command.Password);
            return AuthErrors.InvalidCredentials;
        }

        var passwordVerified = passwordHasher.Verify(command.Password, user.PasswordHash, out var needsRehash);
        if (!passwordVerified)
        {
            return AuthErrors.InvalidCredentials;
        }

        if (needsRehash)
        {
            user.ChangePasswordHash(passwordHasher.Hash(command.Password));
            users.UpdatePasswordHash(user);
        }

        var session = await sessionIssuer.IssueAsync(user, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(session);
    }

    private Task<User?> FindUserAsync(string identifier, CancellationToken cancellationToken) =>
        identifier.Contains('@')
            ? users.FindByEmailAsync(identifier, cancellationToken)
            : users.FindByUserNameAsync(identifier, cancellationToken);
}
