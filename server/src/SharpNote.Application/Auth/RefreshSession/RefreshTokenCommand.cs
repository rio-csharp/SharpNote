using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.RefreshSession;

public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<Result<AuthSessionResponse>>;
