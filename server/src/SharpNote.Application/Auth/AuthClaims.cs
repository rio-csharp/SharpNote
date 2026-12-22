namespace SharpNote.Application.Auth;

public static class AuthClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";
    public const string TokenId = "jti";
    public const string Scope = "scope";
    public const string McpReadScope = "mcp:read";
    public const string McpWriteScope = "mcp:write";
    public const string McpManageScope = "mcp:manage";
}
