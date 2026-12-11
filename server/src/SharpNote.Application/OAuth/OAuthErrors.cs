using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.OAuth;

public static class OAuthErrors
{
    public static Error InvalidRequest(string message) => Error.Validation("invalid_request", message);

    public static Error InvalidClient(string message) => Error.Unauthorized("invalid_client", message);

    public static Error InvalidGrant(string message) => Error.Validation("invalid_grant", message);

    public static Error UnsupportedGrantType(string message) => Error.Validation("unsupported_grant_type", message);

    public static Error InvalidScope(string message) => Error.Validation("invalid_scope", message);

    public static readonly Error GrantNotFound = Error.NotFound("oauth_grant_not_found", "The authorized application was not found.");
}
