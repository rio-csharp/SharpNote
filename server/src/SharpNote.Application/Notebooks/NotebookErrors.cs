using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Notebooks;

public static class NotebookErrors
{
    public static readonly Error NotFound = Error.NotFound("notebook_not_found", "The notebook does not exist.");

    public static readonly Error InTrash = Error.Conflict(
        "notebook_in_trash",
        "The notebook is in the trash. Restore it before changing it."
    );

    public static readonly Error NotInTrash = Error.Conflict("notebook_not_in_trash", "The notebook is not in the trash.");

    public static readonly Error SlugTaken = Error.Conflict("notebook_slug_taken", "This URL slug is already used by another notebook.");

    public static readonly Error InvalidVisibility = Error.Validation(
        "notebook_visibility_invalid",
        "The visibility must be either 'private' or 'public'."
    );

    public static readonly Error ShareOwner = Error.Validation("notebook_share_owner", "The owner always has access to the notebook.");

    public static readonly Error InvalidRole = Error.Validation(
        "notebook_role_invalid",
        "The role must be one of 'read', 'write' or 'manage'."
    );

    public static readonly Error InvalidSort = Error.Validation(
        "notebook_sort_invalid",
        "The sort must be one of 'updated_desc', 'created_desc' or 'title_asc'."
    );

    public static readonly Error PublicAccessCodeNotAllowed = Error.Conflict(
        "notebook_public_access_code_not_allowed",
        "Public notebooks cannot have an access code."
    );
}
