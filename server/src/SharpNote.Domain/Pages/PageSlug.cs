using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Pages;

public static class PageSlug
{
    public const int MaxLength = 80;
    private const string FallbackPrefix = "page";

    public static string Normalize(string? value) => Slug.Normalize(value);

    public static bool IsValid(string? value) => Slug.IsValid(value, MaxLength);

    public static string GenerateFromTitle(string title) => Slug.GenerateFromTitle(title, MaxLength, FallbackPrefix);

    public static string GenerateFallback() => Slug.GenerateFallback(FallbackPrefix);

    public static string AppendRandomSuffix(string baseSlug) => Slug.AppendRandomSuffix(baseSlug, MaxLength);
}
