using SharpNote.Application.Ai;
using SharpNote.Application.Auth;
using SharpNote.Application.Tools;

namespace SharpNote.Host.Authentication;

internal sealed class HttpToolScopeAccessor(IHttpContextAccessor httpContextAccessor) : IToolScopeAccessor
{
    private static readonly object AiPermissionModeItemKey = new();

    public static void SetAiPermissionMode(HttpContext httpContext, AiPermissionMode mode) =>
        httpContext.Items[AiPermissionModeItemKey] = mode;

    public bool HasScope(string scope)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var user = httpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (user.HasClaim(AuthClaims.Scope, scope))
        {
            return true;
        }

        return httpContext!.Items.TryGetValue(AiPermissionModeItemKey, out var value)
            && value is AiPermissionMode mode
            && ModeGrantsScope(mode, scope);
    }

    private static bool ModeGrantsScope(AiPermissionMode mode, string scope) =>
        scope switch
        {
            AuthClaims.McpReadScope => mode >= AiPermissionMode.Read,
            AuthClaims.McpWriteScope => mode >= AiPermissionMode.Write,
            AuthClaims.McpManageScope => mode >= AiPermissionMode.Manage,
            _ => false,
        };
}
