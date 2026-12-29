using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.OAuth.Authorize;

public sealed record ApproveOAuthAuthorizationRequest(
    string ClientId,
    string RedirectUri,
    string ResponseType,
    string? Scope,
    string? State,
    string CodeChallenge,
    string CodeChallengeMethod,
    string? Resource,
    bool Approve,
    string? ApprovedScope = null
);

public sealed record ApproveOAuthAuthorizationResponse(string RedirectUrl);

public sealed record ApproveOAuthAuthorizationCommand(ApproveOAuthAuthorizationRequest Request)
    : ICommand<Result<ApproveOAuthAuthorizationResponse>>;
