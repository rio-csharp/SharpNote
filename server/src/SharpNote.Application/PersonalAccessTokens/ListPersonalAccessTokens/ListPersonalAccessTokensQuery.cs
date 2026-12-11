using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.PersonalAccessTokens.ListPersonalAccessTokens;

public sealed record ListPersonalAccessTokensQuery : IQuery<Result<IReadOnlyList<PersonalAccessTokenResponse>>>;
