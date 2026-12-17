namespace SharpNote.Domain.Blocks;

public static class BlockTypes
{
    public const string Paragraph = "paragraph";
    public const string Heading = "heading";
    public const string Quote = "quote";
    public const string Callout = "callout";
    public const string Toggle = "toggle";
    public const string BulletedList = "bulleted-list";
    public const string NumberedList = "numbered-list";
    public const string Todo = "todo";
    public const string Code = "code";
    public const string Divider = "divider";
    public const string Table = "table";
    public const string Image = "image";
    public const string Audio = "audio";
    public const string Math = "math";
    public const string Footnote = "footnote";

    public static readonly IReadOnlyList<string> All =
    [
        Paragraph,
        Heading,
        Quote,
        Callout,
        Toggle,
        BulletedList,
        NumberedList,
        Todo,
        Code,
        Divider,
        Table,
        Image,
        Audio,
        Math,
        Footnote,
    ];

    private static readonly HashSet<string> ContainerTypes = new(StringComparer.Ordinal)
    {
        Quote,
        Callout,
        Toggle,
        BulletedList,
        NumberedList,
        Todo,
        Footnote,
    };

    private static readonly HashSet<string> AllTypes = new(All, StringComparer.Ordinal);

    public static bool IsKnown(string? type) => type is not null && AllTypes.Contains(type);

    public static bool CanHaveChildren(string? type) => type is not null && ContainerTypes.Contains(type);
}
