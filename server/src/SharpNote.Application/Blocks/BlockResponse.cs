using System.Text.Json;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks;

public sealed record BlockResponse(
    Guid Id,
    Guid? ParentBlockId,
    string Type,
    JsonElement Content,
    string SortKey,
    long Version,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static BlockResponse From(Block block)
    {
        using var document = JsonDocument.Parse(block.ContentJson);
        return new BlockResponse(
            block.Id,
            block.ParentBlockId,
            block.Type,
            document.RootElement.Clone(),
            block.SortKey,
            block.Version,
            block.CreatedAtUtc,
            block.UpdatedAtUtc
        );
    }
}
