using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandHandler(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRegistrationPolicy registration,
    IPasswordHasher passwordHasher,
    IAuthSessionIssuer sessionIssuer
) : ICommandHandler<RegisterCommand, Result<AuthSessionResponse>>
{
    public async Task<Result<AuthSessionResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        if (!registration.AllowsNewUsers)
        {
            return AuthErrors.RegistrationDisabled;
        }

        var email = AuthInput.NormalizeIdentifier(command.Email);
        var userName = AuthInput.NormalizeIdentifier(command.UserName);

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return AuthErrors.EmailAlreadyRegistered;
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            return AuthErrors.UserNameTaken;
        }

        var user = User.Create(
            userName,
            email,
            AuthInput.NormalizeDisplayName(command.DisplayName),
            passwordHasher.Hash(command.Password),
            timeProvider.GetUtcNow()
        );

        users.Add(user);

        var session = await sessionIssuer.IssueAsync(user, cancellationToken);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            return await ConflictAsync(email, userName, cancellationToken);
        }

        return Result.Success(session);
    }

    private async Task<Error> ConflictAsync(string email, string userName, CancellationToken cancellationToken)
    {
        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return AuthErrors.EmailAlreadyRegistered;
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            return AuthErrors.UserNameTaken;
        }

        return Error.Conflict("conflict", "The request conflicts with an existing resource.");
    }
}
