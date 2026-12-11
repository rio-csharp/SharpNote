namespace SharpNote.Application.OAuth.Abstractions;

public interface IOAuthSettings
{
    string PublicBaseUrl { get; }

    string WebBaseUrl { get; }

    string McpResourceUri { get; }

    TimeSpan AccessTokenLifetime { get; }

    TimeSpan RefreshTokenLifetime { get; }

    TimeSpan AuthorizationCodeLifetime { get; }
}
