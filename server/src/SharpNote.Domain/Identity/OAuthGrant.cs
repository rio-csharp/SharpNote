namespace SharpNote.Domain.Identity;

public sealed class OAuthGrant
{
    private OAuthGrant() { }

    private OAuthGrant(Guid sessionId, string clientId, string clientName, string scope, string resource)
    {
        SessionId = sessionId;
        ClientId = clientId;
        ClientName = clientName;
        Scope = scope;
        Resource = resource;
    }

    public Guid SessionId { get; private set; }

    public string ClientId { get; private set; } = string.Empty;

    public string ClientName { get; private set; } = string.Empty;

    public string Scope { get; private set; } = string.Empty;

    public string Resource { get; private set; } = string.Empty;

    public static OAuthGrant Create(Guid sessionId, string clientId, string clientName, string scope, string resource)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("The session ID is required.", nameof(sessionId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        return new OAuthGrant(sessionId, clientId.Trim(), clientName.Trim(), scope.Trim(), resource.Trim());
    }
}
