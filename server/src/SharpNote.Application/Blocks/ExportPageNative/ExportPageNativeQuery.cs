using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ExportPageNative;

public sealed record ExportPageNativeQuery(Guid PageId, string? Code = null) : IQuery<Result<string>>;
