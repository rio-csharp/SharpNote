using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SharpNote.Host.Hosting;

public sealed class MediaWorkerOptions
{
    public const string SectionName = "MediaWorker";

    public string Key { get; set; } = string.Empty;
}

internal static class MediaWorkerAuth
{
    public static bool IsAuthorized(HttpRequest request, IOptions<MediaWorkerOptions> options)
    {
        var configured = options.Value.Key;
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        var supplied = request.Headers[SharpNoteHeaders.MediaWorkerKey].ToString();
        if (string.IsNullOrWhiteSpace(supplied))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configured), Encoding.UTF8.GetBytes(supplied));
    }
}
