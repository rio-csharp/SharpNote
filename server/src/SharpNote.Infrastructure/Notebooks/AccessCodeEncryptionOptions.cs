namespace SharpNote.Infrastructure.Notebooks;

public sealed class AccessCodeEncryptionOptions
{
    public const string SectionName = "AccessCodeEncryption";

    public const int KeyLength = 32;

    public const int MaxKeyIdLength = 24;

    public string Key { get; set; } = string.Empty;

    public string KeyId { get; set; } = "default";

    public Dictionary<string, string> PreviousKeys { get; set; } = [];

    public static bool IsValidKeyId(string? keyId)
        => !string.IsNullOrWhiteSpace(keyId)
            && keyId.Length <= MaxKeyIdLength
            && !keyId.Contains(':');

    public static bool TryReadKey(string? key, out byte[] bytes)
    {
        bytes = [];

        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[KeyLength + 3];

        if (!Convert.TryFromBase64String(key, buffer, out var written) || written != KeyLength)
        {
            return false;
        }

        bytes = buffer[..written].ToArray();
        return true;
    }
}
