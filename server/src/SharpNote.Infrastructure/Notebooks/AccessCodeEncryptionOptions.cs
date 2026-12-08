namespace SharpNote.Infrastructure.Notebooks;

public sealed class AccessCodeEncryptionOptions
{
    public const string SectionName = "AccessCodeEncryption";

    public const int KeyLength = 32;

    public string Key { get; set; } = string.Empty;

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
