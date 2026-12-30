namespace SharpNote.Host.Authentication;

internal static class McpAuthenticationDefaults
{
    public const string OAuthJwtScheme = "OAuthJwt";
    public const string McpBearerScheme = "McpBearer";
    public const string ApiOrMcpBearerScheme = "ApiOrMcpBearer";
    public const string ReadPolicy = "McpRead";
    public const string WritePolicy = "McpWrite";
    public const string MediaReadPolicy = "MediaRead";
    public const string MediaWritePolicy = "MediaWrite";
    public const string BearerPrefix = "Bearer ";
    public const string PatBearerPrefix = "Bearer sn_pat_";
    public const string ClientIdClaim = "client_id";

    public static string ProtectedResourceAuthenticateHeader(string publicBaseUrl) =>
        $"Bearer resource_metadata=\"{publicBaseUrl}/.well-known/oauth-protected-resource\"";
}
