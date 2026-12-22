using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Media.GetMediaQuota;

public sealed record GetMediaQuotaQuery : IRequest<Result<MediaQuotaResponse>>;
