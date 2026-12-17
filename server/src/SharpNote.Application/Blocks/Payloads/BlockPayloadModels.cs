using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Payloads;

public sealed record NormalizedBlockPayload(string ContentJson, string PlainText);

public sealed record ParagraphPayload(Spans Spans);

public sealed record HeadingPayload(int Level, Spans Spans);

public sealed record QuotePayload(Spans Spans);

public sealed record CalloutPayload(CalloutVariant Variant, Spans Spans);

public sealed record TogglePayload(Spans Spans);

public sealed record BulletedListPayload(Spans Spans);

public sealed record NumberedListPayload(Spans Spans, int? Start = null);

public sealed record TodoPayload(bool Checked, Spans Spans);

public sealed record CodePayload(string Code, string Language, string? Caption = null);

public sealed record DividerPayload;

public sealed record TablePayload(
    IReadOnlyList<TableColumnAlignment> Alignments,
    IReadOnlyList<Spans>? Header,
    IReadOnlyList<IReadOnlyList<Spans>> Rows
);

public sealed record ImagePayload(string Url, string? Alt = null, string? Caption = null);

public sealed record AudioPayload(string Url, string? Title = null, string? SubtitleUrl = null, string? Caption = null);

public sealed record MathPayload(string Expression);

public sealed record FootnotePayload(string Identifier, Spans Spans);
