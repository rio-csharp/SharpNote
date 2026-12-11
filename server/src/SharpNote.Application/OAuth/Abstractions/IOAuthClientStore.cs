using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Abstractions;

public interface IOAuthClientStore
{
    void Add(OAuthClient client);

    Task<OAuthClient?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken);
}

public sealed record ResolvedOAuthClient(string ClientId, string ClientName, IReadOnlyList<string> RedirectUris);

public interface IOAuthClientMetadataResolver
{
    Task<ResolvedOAuthClient?> ResolveAsync(string clientId, CancellationToken cancellationToken);
}
