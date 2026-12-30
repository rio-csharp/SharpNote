using System.Text;
using Microsoft.Extensions.AI;

namespace SharpNote.Application.Ai;

internal sealed class ReasoningItemAccumulator
{
    private readonly List<ReasoningItemBuffer> _items = [];

    public bool TryAppend(TextReasoningContent reasoningContent, out string? deltaText)
    {
        deltaText = null;
        var itemId = AiMessageMapper.ExtractReasoningItemId(reasoningContent);
        var hasText = !string.IsNullOrEmpty(reasoningContent.Text);
        var hasProtected = !string.IsNullOrEmpty(reasoningContent.ProtectedData);
        if (!hasText && !hasProtected && string.IsNullOrEmpty(itemId))
        {
            return false;
        }

        ReasoningItemBuffer current;
        if (_items.Count == 0 || ShouldStartNewItem(_items[^1], itemId, reasoningContent.ProtectedData, hasText))
        {
            current = new ReasoningItemBuffer();
            _items.Add(current);
        }
        else
        {
            current = _items[^1];
        }

        if (hasText)
        {
            current.Text.Append(reasoningContent.Text);
            deltaText = reasoningContent.Text;
        }

        if (hasProtected)
        {
            current.ProtectedData = reasoningContent.ProtectedData;
        }

        if (!string.IsNullOrEmpty(itemId))
        {
            current.ReasoningItemId = itemId;
        }

        return true;
    }

    public (List<StoredReasoningItem> Items, string? CombinedText, string? ProtectedData) Build(string? model, string? baseUrl)
    {
        var storedItems = _items
            .Select(item => new StoredReasoningItem(
                item.Text.Length > 0 ? item.Text.ToString() : null,
                item.ProtectedData,
                item.ReasoningItemId
            ))
            .ToList();

        var textParts = storedItems.Where(i => !string.IsNullOrEmpty(i.Text)).Select(i => i.Text!).ToList();
        var combinedText = textParts.Count > 0 ? string.Join("\n\n", textParts) : null;
        var protectedData = AiMessageMapper.SerializeReasoningData(storedItems, model, baseUrl);
        return (storedItems, combinedText, protectedData);
    }

    private static bool ShouldStartNewItem(
        ReasoningItemBuffer current,
        string? incomingItemId,
        string? incomingProtectedData,
        bool hasIncomingText
    )
    {
        if (
            !string.IsNullOrEmpty(incomingItemId)
            && !string.IsNullOrEmpty(current.ReasoningItemId)
            && !string.Equals(incomingItemId, current.ReasoningItemId, StringComparison.Ordinal)
        )
        {
            return true;
        }

        if (
            !string.IsNullOrEmpty(incomingProtectedData)
            && !string.IsNullOrEmpty(current.ProtectedData)
            && !string.Equals(incomingProtectedData, current.ProtectedData, StringComparison.Ordinal)
        )
        {
            return true;
        }

        return hasIncomingText
            && !string.IsNullOrEmpty(current.ProtectedData)
            && (string.IsNullOrEmpty(incomingItemId) || !string.Equals(incomingItemId, current.ReasoningItemId, StringComparison.Ordinal));
    }

    private sealed class ReasoningItemBuffer
    {
        public StringBuilder Text { get; } = new();

        public string? ProtectedData { get; set; }

        public string? ReasoningItemId { get; set; }
    }
}
