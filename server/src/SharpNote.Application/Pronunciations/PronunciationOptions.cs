namespace SharpNote.Application.Pronunciations;

public sealed class PronunciationOptions
{
    public const string SectionName = "Pronunciation";

    public bool Enabled { get; set; }

    public string Provider { get; set; } = "MerriamWebster";

    public string Dictionary { get; set; } = "collegiate";

    public string ApiKey { get; set; } = string.Empty;

    public int DailyLimit { get; set; } = 1000;

    public int NotFoundCacheDays { get; set; } = 7;
}
