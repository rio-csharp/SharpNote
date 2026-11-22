using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Auth.Profile;

public sealed record GetCurrentUserQuery : IQuery<Result<UserProfileResponse>>;
