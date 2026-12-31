using SharpNote.Domain.Media;

namespace SharpNote.Application.Media;

public static class MediaFileRules
{
    private static readonly Dictionary<string, (MediaKind Kind, string ContentType)> ExtensionMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = (MediaKind.Image, "image/jpeg"),
        [".jpeg"] = (MediaKind.Image, "image/jpeg"),
        [".png"] = (MediaKind.Image, "image/png"),
        [".gif"] = (MediaKind.Image, "image/gif"),
        [".webp"] = (MediaKind.Image, "image/webp"),
        [".avif"] = (MediaKind.Image, "image/avif"),
        [".mp3"] = (MediaKind.Audio, "audio/mpeg"),
        [".wav"] = (MediaKind.Audio, "audio/wav"),
        [".ogg"] = (MediaKind.Audio, "audio/ogg"),
        [".m4a"] = (MediaKind.Audio, "audio/mp4"),
        [".aac"] = (MediaKind.Audio, "audio/aac"),
        [".webm"] = (MediaKind.Audio, "audio/webm"),
        [".flac"] = (MediaKind.Audio, "audio/flac"),
        [".vtt"] = (MediaKind.Subtitle, "text/vtt"),
        [".srt"] = (MediaKind.Subtitle, "application/x-subrip"),
    };

    private static readonly Dictionary<string, (MediaKind Kind, string Extension, string NormalizedContentType)> MimeMap = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["image/jpeg"] = (MediaKind.Image, ".jpg", "image/jpeg"),
        ["image/png"] = (MediaKind.Image, ".png", "image/png"),
        ["image/gif"] = (MediaKind.Image, ".gif", "image/gif"),
        ["image/webp"] = (MediaKind.Image, ".webp", "image/webp"),
        ["image/avif"] = (MediaKind.Image, ".avif", "image/avif"),
        ["audio/mpeg"] = (MediaKind.Audio, ".mp3", "audio/mpeg"),
        ["audio/mp3"] = (MediaKind.Audio, ".mp3", "audio/mpeg"),
        ["audio/wav"] = (MediaKind.Audio, ".wav", "audio/wav"),
        ["audio/x-wav"] = (MediaKind.Audio, ".wav", "audio/wav"),
        ["audio/ogg"] = (MediaKind.Audio, ".ogg", "audio/ogg"),
        ["audio/mp4"] = (MediaKind.Audio, ".m4a", "audio/mp4"),
        ["audio/x-m4a"] = (MediaKind.Audio, ".m4a", "audio/mp4"),
        ["audio/aac"] = (MediaKind.Audio, ".aac", "audio/aac"),
        ["audio/webm"] = (MediaKind.Audio, ".webm", "audio/webm"),
        ["audio/flac"] = (MediaKind.Audio, ".flac", "audio/flac"),
        ["text/vtt"] = (MediaKind.Subtitle, ".vtt", "text/vtt"),
        ["application/x-subrip"] = (MediaKind.Subtitle, ".srt", "application/x-subrip"),
    };

    public static bool TryResolve(
        string? fileName,
        string? contentType,
        MediaKind? requestedKind,
        out MediaKind kind,
        out string normalizedContentType,
        out string extension,
        out string sanitizedFileName
    )
    {
        kind = default;
        normalizedContentType = string.Empty;
        extension = string.Empty;
        sanitizedFileName = SanitizeFileName(fileName);

        if (sanitizedFileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (sanitizedFileName.Length > MediaAsset.MaxFileNameLength)
        {
            sanitizedFileName = sanitizedFileName[..MediaAsset.MaxFileNameLength];
        }

        var ext = Path.GetExtension(sanitizedFileName);
        var cleanMime = NormalizeMime(contentType);

        if (!string.IsNullOrEmpty(ext) && ExtensionMap.TryGetValue(ext, out var byExt))
        {
            if (requestedKind is { } req && req != byExt.Kind)
            {
                return false;
            }

            kind = byExt.Kind;
            normalizedContentType = byExt.ContentType;
            extension = ext.ToLowerInvariant();
            return true;
        }

        if (!string.IsNullOrEmpty(cleanMime) && MimeMap.TryGetValue(cleanMime, out var byMime))
        {
            if (requestedKind is { } req && req != byMime.Kind)
            {
                return false;
            }

            kind = byMime.Kind;
            normalizedContentType = byMime.NormalizedContentType;
            extension = byMime.Extension;
            var baseName = string.IsNullOrEmpty(ext) ? sanitizedFileName : sanitizedFileName[..^ext.Length];
            var maxBaseLength = Math.Max(1, MediaAsset.MaxFileNameLength - extension.Length);
            if (baseName.Length > maxBaseLength)
            {
                baseName = baseName[..maxBaseLength];
            }

            sanitizedFileName = $"{baseName}{extension}";
            return true;
        }

        return false;
    }

    public static bool TryParseKind(string? value, out MediaKind? kind)
    {
        kind = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "image":
                kind = MediaKind.Image;
                return true;
            case "audio":
                kind = MediaKind.Audio;
                return true;
            case "subtitle":
                kind = MediaKind.Subtitle;
                return true;
            default:
                return false;
        }
    }

    public static string FormatKind(MediaKind kind) =>
        kind switch
        {
            MediaKind.Image => "image",
            MediaKind.Audio => "audio",
            MediaKind.Subtitle => "subtitle",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public static IReadOnlyList<string> GetAllowedExtensions(MediaKind? kind = null) =>
        ExtensionMap
            .Where(pair => kind is null || pair.Value.Kind == kind.Value)
            .Select(pair => pair.Key)
            .OrderBy(ext => ext, StringComparer.Ordinal)
            .ToArray();

    private static string NormalizeMime(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return string.Empty;
        }

        var semi = contentType.IndexOf(';');
        return (semi >= 0 ? contentType[..semi] : contentType).Trim().ToLowerInvariant();
    }

    private static string SanitizeFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return "file";
        }

        var cleaned = new string(name.Where(ch => !char.IsControl(ch) && ch is not '/' and not '\\').ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return "file";
        }

        return cleaned;
    }
}
