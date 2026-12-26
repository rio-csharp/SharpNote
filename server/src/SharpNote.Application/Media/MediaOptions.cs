namespace SharpNote.Application.Media;

public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public string Endpoint { get; set; } = string.Empty;

    public string Bucket { get; set; } = string.Empty;

    public string Region { get; set; } = "auto";

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;

    public bool ForcePathStyle { get; set; } = true;

    public long MaxTotalStorageBytes { get; set; } = 100L * 1024 * 1024 * 1024;

    public long MaxFileSizeBytes { get; set; } = 20L * 1024 * 1024;

    // Measures currently stored media created since UTC midnight, not cumulative deleted-and-reuploaded traffic.
    public long DailyUploadLimitBytes { get; set; }
}
