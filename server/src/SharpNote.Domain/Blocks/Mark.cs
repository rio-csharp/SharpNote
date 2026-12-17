namespace SharpNote.Domain.Blocks;

public static class MarkKinds
{
    public const string Bold = "bold";
    public const string Italic = "italic";
    public const string Underline = "underline";
    public const string Strike = "strike";
    public const string Code = "code";
    public const string Kbd = "kbd";
    public const string Sup = "sup";
    public const string Sub = "sub";
    public const string Math = "math";
    public const string Link = "link";
    public const string Color = "color";
    public const string Highlight = "highlight";
    public const string FootnoteRef = "footnoteRef";
    public const string Pronunciation = "pronunciation";
    public const string Audio = "audio";
    public const string AudioButton = "audioButton";
}

public sealed record Mark : IComparable<Mark>
{
    public const int MaxHrefLength = 2048;
    public const int MaxFootnoteIdLength = 64;

    private Mark(string kind, string? href = null, PaletteColor? color = null, string? footnoteId = null)
    {
        Kind = kind;
        Href = href;
        Color = color;
        FootnoteId = footnoteId;
    }

    public string Kind { get; }

    public string? Href { get; }

    public PaletteColor? Color { get; }

    public string? FootnoteId { get; }

    public static readonly Mark Bold = new(MarkKinds.Bold);
    public static readonly Mark Italic = new(MarkKinds.Italic);
    public static readonly Mark Underline = new(MarkKinds.Underline);
    public static readonly Mark Strike = new(MarkKinds.Strike);
    public static readonly Mark Code = new(MarkKinds.Code);
    public static readonly Mark Kbd = new(MarkKinds.Kbd);
    public static readonly Mark Sup = new(MarkKinds.Sup);
    public static readonly Mark Sub = new(MarkKinds.Sub);
    public static readonly Mark Math = new(MarkKinds.Math);
    public static readonly Mark Pronunciation = new(MarkKinds.Pronunciation);

    public static Mark CreateAudio(string href)
    {
        if (!IsValidMediaUrl(href, out var normalized))
        {
            throw new ArgumentException("Audio href must be an http(s) URL or site-relative path.", nameof(href));
        }

        return new Mark(MarkKinds.Audio, href: normalized);
    }

    public static Mark CreateAudioButton(string href)
    {
        if (!IsValidMediaUrl(href, out var normalized))
        {
            throw new ArgumentException("Audio button href must be an http(s) URL or site-relative path.", nameof(href));
        }

        return new Mark(MarkKinds.AudioButton, href: normalized);
    }

    public static Mark CreateLink(string href)
    {
        if (!IsValidLinkHref(href, out var normalized))
        {
            throw new ArgumentException("Link href must be an http(s), mailto, or #anchor URL.", nameof(href));
        }

        return new Mark(MarkKinds.Link, href: normalized);
    }

    public static Mark CreateColor(PaletteColor color)
    {
        if (!Enum.IsDefined(color))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }

        return new Mark(MarkKinds.Color, color: color);
    }

    public static Mark CreateHighlight(PaletteColor color)
    {
        if (!Enum.IsDefined(color))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }

        return new Mark(MarkKinds.Highlight, color: color);
    }

    public static Mark CreateFootnoteRef(string id)
    {
        if (!IsValidFootnoteId(id, out var normalized))
        {
            throw new ArgumentException("Footnote identifier is invalid.", nameof(id));
        }

        return new Mark(MarkKinds.FootnoteRef, footnoteId: normalized);
    }

    public static bool IsValidLinkHref(string? href, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(href))
        {
            return false;
        }

        var trimmed = href.Trim();
        if (trimmed.Length > MaxHrefLength)
        {
            return false;
        }

        if (trimmed.StartsWith('#'))
        {
            if (trimmed.Length == 1 || trimmed.Any(char.IsControl))
            {
                return false;
            }

            normalized = trimmed;
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }

    public static bool IsValidMediaUrl(string? url, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var trimmed = url.Trim();
        if (trimmed.Length > MaxHrefLength || trimmed.Any(char.IsControl))
        {
            return false;
        }

        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            normalized = trimmed;
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }

    public static bool IsValidFootnoteId(string? id, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var trimmed = id.Trim();
        if (trimmed.Length > MaxFootnoteIdLength || trimmed.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }

    public int CompareTo(Mark? other)
    {
        if (other is null)
        {
            return 1;
        }

        var kindOrder = string.CompareOrdinal(Kind, other.Kind);
        if (kindOrder != 0)
        {
            return kindOrder;
        }

        var hrefOrder = string.CompareOrdinal(Href, other.Href);
        if (hrefOrder != 0)
        {
            return hrefOrder;
        }

        var colorOrder = Nullable.Compare(Color, other.Color);
        if (colorOrder != 0)
        {
            return colorOrder;
        }

        return string.CompareOrdinal(FootnoteId, other.FootnoteId);
    }
}
