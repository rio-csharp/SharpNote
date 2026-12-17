namespace SharpNote.Domain.Pronunciations;

public sealed class PronunciationDailyUsage
{
    private PronunciationDailyUsage(DateOnly dateUtc, int requestCount)
    {
        DateUtc = dateUtc;
        RequestCount = requestCount;
    }

    private PronunciationDailyUsage() { }

    public DateOnly DateUtc { get; private set; }

    public int RequestCount { get; private set; }

    public static PronunciationDailyUsage Create(DateOnly dateUtc, int initialCount = 1) => new(dateUtc, initialCount);

    public void Increment() => RequestCount++;
}
