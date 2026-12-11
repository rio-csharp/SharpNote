using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.PersonalAccessTokens.RevokePersonalAccessToken;

public sealed record RevokePersonalAccessTokenCommand(Guid TokenId) : ICommand<Result>;
