namespace SharpNote.Host.Controllers;

public sealed record MediaAuthorizeResponse(string StorageKey, string ContentType, string Sha256, long SizeBytes);
