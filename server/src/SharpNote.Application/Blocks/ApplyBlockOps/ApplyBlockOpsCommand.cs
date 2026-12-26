using System.ComponentModel;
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

public sealed record BlockVersionExpectation(Guid BlockId, long BaseVersion);

public sealed record BlockOpRequest(
    string Op,
    string? BlockId = null,
    string? TempId = null,
    string? Type = null,
    string? ParentBlockId = null,
    [property: Description(
        "Place the block after this sibling's ID or temporary ID. Null or omission puts it first among its destination siblings. Empty string '' is rejected. To append, supply the last remaining sibling ID (or null if none remain)."
    )]
        string? AfterBlockId = null,
    JsonElement? Content = null,
    long? BaseVersion = null,
    [property: Description(
        "For delete operations, the expected descendant blocks and their base versions. Omit or pass empty when deleting a block with no children; must match all current descendants when deleting a container."
    )]
        IReadOnlyList<BlockVersionExpectation>? ExpectedDescendants = null
);

public sealed record ApplyBlockOpsRequest(IReadOnlyList<BlockOpRequest> Ops);

public sealed record BlockOpResultResponse(string Op, Guid BlockId, string? TempId, long? Version);

public sealed record ApplyBlockOpsResponse(IReadOnlyList<BlockOpResultResponse> Results, DateTimeOffset PageUpdatedAtUtc);

public sealed record ApplyBlockOpsCommand(Guid PageId, IReadOnlyList<BlockOpRequest> Ops) : ICommand<Result<ApplyBlockOpsResponse>>;
