using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.PersonalAccessTokens;

public static class PersonalAccessTokenErrors
{
    public static readonly Error NotFound = Error.NotFound("personal_access_token_not_found", "The personal access token was not found.");

    public static readonly Error InvalidScope = Error.Validation(
        "invalid_personal_access_token_scope",
        "The personal access token scope must be 'read', 'write', or 'manage'."
    );

    public static readonly Error InvalidExpiration = Error.Validation(
        "invalid_personal_access_token_expiration",
        "The expiration time must be in the future."
    );

    public static readonly Error LimitReached = Error.Conflict(
        "personal_access_token_limit_reached",
        "You have reached the maximum number of active personal access tokens."
    );
}
