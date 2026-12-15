using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ImportPageNative;

public sealed record ImportPageNativeCommand(Guid PageId, string Document, string Mode) : ICommand<Result<IReadOnlyList<BlockResponse>>>;
