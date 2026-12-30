using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Payloads;

public sealed record NormalizedBlockPayload(string ContentJson, string PlainText);

public abstract record BlockPayload;

public sealed record ParagraphPayload(Spans Spans) : BlockPayload;

public sealed record HeadingPayload(int Level, Spans Spans) : BlockPayload;

public sealed record QuotePayload(Spans Spans) : BlockPayload;

public sealed record CalloutPayload(CalloutVariant Variant, Spans Spans) : BlockPayload;

public sealed record TogglePayload(Spans Spans) : BlockPayload;

public sealed record BulletedListPayload(Spans Spans) : BlockPayload;

public sealed record NumberedListPayload(Spans Spans, int? Start = null) : BlockPayload;

public sealed record TodoPayload(bool Checked, Spans Spans) : BlockPayload;

public sealed record CodePayload(string Code, string Language, string? Caption = null) : BlockPayload;

public sealed record DividerPayload : BlockPayload;

public sealed record TablePayload(
    IReadOnlyList<TableColumnAlignment> Alignments,
    IReadOnlyList<Spans>? Header,
    IReadOnlyList<IReadOnlyList<Spans>> Rows
) : BlockPayload;

public sealed record ImagePayload(string Url, string? Alt = null, string? Caption = null) : BlockPayload;

public sealed record AudioPayload(string Url, string? Title = null, string? SubtitleUrl = null, string? Caption = null) : BlockPayload;

public sealed record MathPayload(string Expression) : BlockPayload;

public sealed record FootnotePayload(string Identifier, Spans Spans) : BlockPayload;
