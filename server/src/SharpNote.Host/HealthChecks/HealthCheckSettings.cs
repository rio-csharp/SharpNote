namespace SharpNote.Host.HealthChecks;

public sealed class HealthCheckSettings
{
    public const string SectionName = "HealthChecks";

    // Must stay below the probe's own timeoutSeconds, so a hung dependency fails the probe here first.
    public int ReadyTimeoutSeconds { get; set; } = 5;
}
