using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks;

public static class BlockErrors
{
    public static readonly Error NotFound = Error.NotFound("block_not_found", "The block does not exist.");

    public static readonly Error ParentNotFound = Error.NotFound("block_parent_not_found", "The parent block does not exist.");

    public static readonly Error AfterBlockNotFound = Error.NotFound(
        "block_after_not_found",
        "The sibling block to insert after does not exist."
    );

    public static readonly Error PageCannotHaveContent = Error.Conflict(
        "page_cannot_have_content",
        "Folder pages cannot have content blocks."
    );

    public static readonly Error PageArchived = Error.Conflict(
        "page_archived",
        "The page is archived and its content is read-only. Unarchive it before editing."
    );

    public static readonly Error VersionConflict = Error.Conflict(
        "block_version_conflict",
        "The block was modified by another request. Reload and retry."
    );

    public static readonly Error TypeChangeHasChildren = Error.Conflict(
        "block_type_change_has_children",
        "Cannot change a container block with children into a block type that does not support children."
    );

    public static readonly Error CycleDetected = Error.Conflict(
        "block_move_cycle",
        "A block cannot be moved under itself or one of its descendants."
    );

    public static readonly Error MaxDepthExceeded = Error.Conflict(
        "block_max_depth_exceeded",
        $"Blocks cannot be nested more than {Block.MaxDepth} levels deep."
    );

    public static readonly Error MaxBlocksExceeded = Error.Conflict(
        "page_max_blocks_exceeded",
        $"A page cannot contain more than {Block.MaxBlocksPerPage} blocks."
    );

    public static Error InvalidType(string? type) =>
        Error.Validation("block_type_invalid", $"Unknown block type '{type ?? string.Empty}'.");

    public static Error InvalidPayload(string message) => Error.Validation("block_payload_invalid", message);

    public static Error ParentCannotHaveChildren(string type) =>
        Error.Validation("block_parent_cannot_have_children", $"Block type '{type}' cannot contain child blocks.");

    public static Error DuplicateTempId(string tempId) =>
        Error.Validation("block_duplicate_temp_id", $"Duplicate tempId '{tempId}' in batch.");

    public static Error InvalidTempId(string tempId) => Error.Validation("block_invalid_temp_id", $"TempId '{tempId}' cannot be a GUID.");

    public static Error UnknownTempId(string tempId) =>
        Error.Validation("block_unknown_temp_id", $"Reference to unknown tempId '{tempId}' in batch.");
}
