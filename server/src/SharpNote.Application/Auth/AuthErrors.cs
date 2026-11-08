using SharpNote.Application.Common;

namespace SharpNote.Application.Auth;

public static class AuthErrors
{
    public static readonly Error EmailAlreadyRegistered =
        Error.Conflict("email_already_registered", "This email address is already registered.");

    public static readonly Error UserNameTaken =
        Error.Conflict("user_name_taken", "This user name is already taken.");

    public static readonly Error InvalidEmail =
        Error.Validation("invalid_email", "The email address is not valid.");

    public static readonly Error InvalidUserName =
        Error.Validation("invalid_user_name", "The user name must be between 3 and 32 characters and contain only letters, digits or underscores.");

    public static readonly Error InvalidDisplayName =
        Error.Validation("invalid_display_name", "The display name must be between 1 and 40 characters.");

    public static readonly Error WeakPassword =
        Error.Validation("weak_password", "The password must be at least 8 characters long.");
}
