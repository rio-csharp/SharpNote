using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Register;

public sealed record RegisterCommand(string Email, string UserName, string Password, string DisplayName)
    : ICommand<Result<AuthSessionResponse>>;
