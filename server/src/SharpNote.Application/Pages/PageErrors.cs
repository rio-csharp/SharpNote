using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public static class PageErrors
{
    public static readonly Error NotFound = Error.NotFound("page_not_found", "The page does not exist.");

    public static readonly Error ParentNotFound = Error.NotFound("page_parent_not_found", "The parent page does not exist.");

    public static readonly Error AfterPageNotFound = Error.NotFound(
        "page_after_not_found",
        "The sibling page to insert after does not exist."
    );

    public static readonly Error SlugTaken = Error.Conflict(
        "page_slug_taken",
        "This URL slug is already used by another page in this notebook."
    );

    public static readonly Error InvalidKind = Error.Validation(
        "page_kind_invalid",
        "The page kind must be either 'document' or 'folder'."
    );

    public static readonly Error InTrash = Error.Conflict("page_in_trash", "The page is in the trash. Restore it before changing it.");

    public static readonly Error NotInTrash = Error.Conflict("page_not_in_trash", "The page is not in the trash.");

    public static readonly Error NotTrashRoot = Error.Conflict(
        "page_not_trash_root",
        "This page was trashed with a parent page. Restore or delete its trashed root page instead."
    );

    public static readonly Error CycleDetected = Error.Conflict(
        "page_move_cycle",
        "A page cannot be moved under itself or one of its descendants."
    );

    public static readonly Error MaxDepthExceeded = Error.Conflict(
        "page_max_depth_exceeded",
        $"Pages cannot be nested more than {Page.MaxDepth} levels deep."
    );
}
