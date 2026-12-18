namespace SharpNote.Application.Media.Shared;

internal static class MediaLocalStorageGate
{
    public static SemaphoreSlim Lock { get; } = new(1, 1);
}
