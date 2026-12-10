using System.Text.Json;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ApplyBlockOps;

public static class BlockOpNames
{
    public const string Insert = "insert";
    public const string Update = "update";
    public const string Move = "move";
    public const string Delete = "delete";
}

public sealed record BlockOpRequest(
    string Op,
    string? BlockId = null,
    string? TempId = null,
    string? Type = null,
    string? ParentBlockId = null,
    string? AfterBlockId = null,
    JsonElement? Content = null,
    long? BaseVersion = null
);

public sealed record ApplyBlockOpsRequest(IReadOnlyList<BlockOpRequest> Ops);

public sealed record BlockOpResultResponse(string Op, Guid BlockId, string? TempId, string? SortKey, long? Version);

public sealed record RekeyedBlockResponse(Guid BlockId, string SortKey);

public sealed record ApplyBlockOpsResponse(
    IReadOnlyList<BlockOpResultResponse> Results,
    IReadOnlyList<RekeyedBlockResponse> Rekeyed,
    DateTimeOffset PageUpdatedAtUtc
);

public sealed record ApplyBlockOpsCommand(Guid PageId, IReadOnlyList<BlockOpRequest> Ops) : ICommand<Result<ApplyBlockOpsResponse>>;
