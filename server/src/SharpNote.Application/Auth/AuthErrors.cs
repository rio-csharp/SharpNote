using SharpNote.Application.Common;

namespace SharpNote.Application.Auth;

public static class AuthErrors
{
    public static readonly Error EmailAlreadyRegistered =
        Error.Conflict("email_already_registered", "This email address is already registered.");

    public static readonly Error UserNameTaken =
        Error.Conflict("user_name_taken", "This user name is already taken.");
}
