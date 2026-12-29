using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.OAuth.Grants;

public sealed record RevokeOAuthGrantCommand(Guid SessionId) : ICommand<Result>;
