using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.OAuth.Authorize;

public sealed record OAuthAuthorizationContextResponse(
    string ClientId,
    string ClientName,
    string RedirectUri,
    IReadOnlyList<string> Scopes,
    string Resource,
    string? State,
    bool HasActiveGrant
);

public sealed record PrepareOAuthAuthorizationQuery(
    string? ClientId,
    string? RedirectUri,
    string? ResponseType,
    string? Scope,
    string? State,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Resource
) : IQuery<Result<OAuthAuthorizationContextResponse>>;
