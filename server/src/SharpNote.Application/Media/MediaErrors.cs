using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Media;

public static class MediaErrors
{
    public static Error EmptyFile() => Error.Validation("media.empty_file", "Uploaded file must not be empty.");

    public static Error FileTooLarge(long maxBytes) =>
        Error.PayloadTooLarge("media.file_too_large", $"File exceeds the maximum allowed size of {maxBytes} bytes.");

    public static Error UnsupportedFileType(string message) => Error.Validation("media.unsupported_file_type", message);

    public static Error StorageQuotaExceeded() =>
        Error.InsufficientStorage("media.storage_quota_exceeded", "Your media storage quota has been reached.");

    public static Error InstanceStorageLimitReached() =>
        Error.ServiceUnavailable("media.instance_storage_limit_reached", "Storage capacity limit has been reached.");

    public static Error StorageUnavailable() =>
        Error.ServiceUnavailable("media.storage_unavailable", "Media storage is temporarily unavailable.");

    public static Error NotFound() => Error.NotFound("media.not_found", "Media asset was not found.");

    public static Error Forbidden() => Error.Forbidden("media.forbidden", "You do not have permission to manage this media asset.");

    public static Error InvalidUploadTicket() =>
        Error.Unauthorized("media.invalid_upload_ticket", "Upload ticket is invalid, expired, or already used.");
}
