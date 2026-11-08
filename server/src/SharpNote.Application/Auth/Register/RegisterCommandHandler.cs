using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Register;

public sealed class RegisterCommandHandler(IUserRepository users, IPasswordHasher passwordHasher)
    : ICommandHandler<RegisterCommand, Result<RegisterResponse>>
{
    public async Task<Result<RegisterResponse>> Handle(RegisterCommand command, CancellationToken cancellationToken)
    {
        var email = AuthInput.NormalizeIdentifier(command.Email);
        var userName = AuthInput.NormalizeIdentifier(command.UserName);

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return Result.Failure<RegisterResponse>(AuthErrors.EmailAlreadyRegistered);
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            return Result.Failure<RegisterResponse>(AuthErrors.UserNameTaken);
        }

        var user = User.Create(
            userName,
            email,
            AuthInput.NormalizeDisplayName(command.DisplayName),
            passwordHasher.Hash(command.Password));

        users.Add(user);

        var saveResult = await users.SaveChangesAsync(cancellationToken);

        if (saveResult == UserSaveResult.EmailConflict)
        {
            return Result.Failure<RegisterResponse>(AuthErrors.EmailAlreadyRegistered);
        }

        if (saveResult == UserSaveResult.UserNameConflict)
        {
            return Result.Failure<RegisterResponse>(AuthErrors.UserNameTaken);
        }

        return Result.Success(new RegisterResponse(
            user.Id,
            user.UserName,
            user.Email,
            user.DisplayName,
            user.CreatedAtUtc));
    }
}
