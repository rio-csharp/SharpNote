namespace SharpNote.Application.Media;

public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public string RootPath { get; set; } = string.Empty;

    public long MaxTotalStorageBytes { get; set; } = 1024L * 1024 * 1024;

    public long MaxFileSizeBytes { get; set; } = 25L * 1024 * 1024;
}
