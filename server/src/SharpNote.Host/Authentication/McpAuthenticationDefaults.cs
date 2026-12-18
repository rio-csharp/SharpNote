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
}
