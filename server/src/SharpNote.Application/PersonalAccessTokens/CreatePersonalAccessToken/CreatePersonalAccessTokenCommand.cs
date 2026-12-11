using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed record CreatePersonalAccessTokenCommand(string Name, PersonalAccessTokenScope Scope, DateTimeOffset? ExpiresAtUtc)
    : ICommand<Result<CreatePersonalAccessTokenResponse>>;
