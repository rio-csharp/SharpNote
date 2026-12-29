using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.OAuth.Grants;

public sealed record OAuthGrantResponse(
    Guid SessionId,
    string ClientId,
    string ClientName,
    IReadOnlyList<string> Scopes,
    string Resource,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc
);

public sealed record ListOAuthGrantsQuery : IQuery<Result<IReadOnlyList<OAuthGrantResponse>>>;
