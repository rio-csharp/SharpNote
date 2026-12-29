using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.OAuth.Revoke;

public sealed record RevokeOAuthTokenCommand(string? Token) : ICommand<Result>;
