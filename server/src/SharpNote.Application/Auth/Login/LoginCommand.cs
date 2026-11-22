using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Login;

public sealed record LoginCommand(string Identifier, string Password)
    : ICommand<Result<AuthSessionResponse>>;
