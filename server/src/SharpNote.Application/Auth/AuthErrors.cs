using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Auth;

public static class AuthErrors
{
    public static readonly Error EmailAlreadyRegistered =
        Error.Conflict("email_already_registered", "This email address is already registered.");

    public static readonly Error UserNameTaken =
        Error.Conflict("user_name_taken", "This user name is already taken.");

    public static readonly Error RegistrationDisabled =
        Error.Forbidden("registration_disabled", "Registration is disabled.");

    public static readonly Error InvalidCredentials =
        Error.Unauthorized("invalid_credentials", "The credentials are not valid.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("invalid_refresh_token", "The refresh token is not valid.");

    public static readonly Error InvalidToken =
        Error.Unauthorized("invalid_token", "The access token is not valid.");

    public static readonly Error UserNotFound =
        Error.NotFound("user_not_found", "The user no longer exists.");
}
