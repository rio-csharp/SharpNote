using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Logout;

public sealed record LogoutCommand(string RefreshToken) : ICommand<Result>;
