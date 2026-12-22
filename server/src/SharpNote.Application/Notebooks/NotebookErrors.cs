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

    public static readonly Error TitleTaken = Error.Conflict("notebook_title_taken", "A notebook with this title already exists.");

    public static readonly Error TitleTakenInTrash = Error.Conflict(
        "notebook_title_taken",
        "A notebook in the trash already uses this title."
    );

    public static readonly Error SlugTaken = Error.Conflict("notebook_slug_taken", "This URL slug is already used by another notebook.");

    public static readonly Error SlugTakenInTrash = Error.Conflict(
        "notebook_slug_taken",
        "A notebook in the trash already uses this URL slug."
    );

    public static readonly Error InvalidVisibility = Error.Validation(
        "notebook_visibility_invalid",
        "The visibility must be either 'private' or 'public'."
    );

    public static readonly Error InvalidIcon = Error.Validation("notebook_icon_invalid", "The icon must be a single emoji.");

    public static readonly Error ShareOwner = Error.Validation("notebook_share_owner", "The owner always has access to the notebook.");

    public static readonly Error InvalidRecipient = Error.Validation("notebook_share_recipient_invalid", "Enter a valid username.");

    public static readonly Error RecipientNotFound = Error.Validation(
        "notebook_share_recipient_not_found",
        "No registered user exists with that username."
    );

    public static readonly Error PublicAccessCodeNotAllowed = Error.Conflict(
        "notebook_public_access_code_not_allowed",
        "Public notebooks cannot have an access code."
    );
}
