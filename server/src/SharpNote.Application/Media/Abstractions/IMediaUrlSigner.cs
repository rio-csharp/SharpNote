namespace SharpNote.Application.Media.Abstractions;

public interface IMediaUrlSigner
{
    string SignRelativeUrl(Guid mediaId, TimeSpan lifetime);

    bool Verify(Guid mediaId, long expiresUnixSeconds, string signature);
}
