using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Identity;

public sealed class OAuthClient : Entity
{
    public const int MaxClientIdLength = 128;
    public const int MaxClientNameLength = 120;
    public const int MaxRedirectUris = 10;

    private OAuthClient()
        : base(Guid.Empty) { }

    private OAuthClient(Guid id, string clientId, string clientName, string redirectUrisJson, DateTimeOffset createdAtUtc)
        : base(id)
    {
        ClientId = clientId;
        ClientName = clientName;
        RedirectUrisJson = redirectUrisJson;
        CreatedAtUtc = createdAtUtc;
    }

    public string ClientId { get; private set; } = string.Empty;

    public string ClientName { get; private set; } = string.Empty;

    public string RedirectUrisJson { get; private set; } = "[]";

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static OAuthClient Create(string clientId, string clientName, string redirectUrisJson, DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        var trimmedId = clientId.Trim();
        if (trimmedId.Length > MaxClientIdLength)
        {
            throw new ArgumentException($"Client ID must be at most {MaxClientIdLength} characters.", nameof(clientId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        var trimmedName = clientName.Trim();
        if (trimmedName.Length > MaxClientNameLength)
        {
            throw new ArgumentException($"Client name must be at most {MaxClientNameLength} characters.", nameof(clientName));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUrisJson);

        return new OAuthClient(Guid.CreateVersion7(), trimmedId, trimmedName, redirectUrisJson, createdAtUtc);
    }
}
