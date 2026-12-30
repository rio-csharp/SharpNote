using System.Text;

namespace SharpNote.Domain.Blocks;

public sealed record TextSpan(string Text, IReadOnlyList<Mark> Marks);

public sealed class Spans
{
    public static readonly Spans Empty = new([]);

    private Spans(IReadOnlyList<TextSpan> items) => Items = items;

    public IReadOnlyList<TextSpan> Items { get; }

    public static Spans Create(IEnumerable<TextSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);

        var normalized = new List<TextSpan>();
        foreach (var span in spans)
        {
            if (string.IsNullOrEmpty(span.Text))
            {
                continue;
            }

            var text = span.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            var marks = NormalizeMarks(span.Marks);

            if (normalized.Count > 0 && CanMerge(normalized[^1].Marks, marks))
            {
                normalized[^1] = new TextSpan(normalized[^1].Text + text, normalized[^1].Marks);
            }
            else
            {
                normalized.Add(new TextSpan(text, marks));
            }
        }

        return normalized.Count == 0 ? Empty : new Spans(normalized);
    }

    public static Spans FromPlainText(string? text) => string.IsNullOrEmpty(text) ? Empty : Create([new TextSpan(text, [])]);

    public string ToPlainText()
    {
        if (Items.Count == 0)
        {
            return string.Empty;
        }

        if (Items.Count == 1)
        {
            return Items[0].Text;
        }

        var builder = new StringBuilder();
        foreach (var item in Items)
        {
            builder.Append(item.Text);
        }

        return builder.ToString();
    }

    private static IReadOnlyList<Mark> NormalizeMarks(IReadOnlyList<Mark>? marks)
    {
        if (marks is null || marks.Count == 0)
        {
            return [];
        }

        var byKind = new Dictionary<string, Mark>(StringComparer.Ordinal);
        foreach (var mark in marks)
        {
            byKind[mark.Kind] = mark;
        }

        var sorted = byKind.Values.ToList();
        sorted.Sort();
        return sorted;
    }

    private static bool CanMerge(IReadOnlyList<Mark> left, IReadOnlyList<Mark> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (left[i].Kind is MarkKinds.Math or MarkKinds.AudioButton || !left[i].Equals(right[i]))
            {
                return false;
            }
        }

        return true;
    }
}
