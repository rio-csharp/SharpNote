namespace SharpNote.Application.Ai;

public sealed class AiOptions
{
    public const string SectionName = "AI";

    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public int MaxToolIterations { get; set; } = 8;
    public int CompactThresholdTokens { get; set; } = 64_000;
    public string CompactPrompt { get; set; } = "";
}
