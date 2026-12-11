using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed record CreatePersonalAccessTokenCommand(string Name, string Scope, DateTimeOffset? ExpiresAtUtc)
    : ICommand<Result<CreatePersonalAccessTokenResponse>>;
