using System.Text.Json;
using ModelContextProtocol;
using SharpNote.Application.Auth;
using SharpNote.Application.Common;

namespace SharpNote.Host.Mcp;

internal static class McpExecution
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static void RequireWriteScope(IHttpContextAccessor httpContextAccessor) =>
        RequireScope(httpContextAccessor, AuthClaims.McpWriteScope);

    public static void RequireManageScope(IHttpContextAccessor httpContextAccessor) =>
        RequireScope(httpContextAccessor, AuthClaims.McpManageScope);

    private static void RequireScope(IHttpContextAccessor httpContextAccessor, string scope)
    {
        if (httpContextAccessor.HttpContext?.User.HasClaim(AuthClaims.Scope, scope) != true)
        {
            throw new McpException($"insufficient_scope: This operation requires '{scope}' permission.");
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public static T Unwrap<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return result.Value!;
        }

        throw new McpException($"{result.Error!.Code}: {result.Error.Message}");
    }

    public static string UnwrapToJson<T>(Result<T> result) => Serialize(Unwrap(result));

    public static string UnwrapUnit(Result result, string successMessage = "ok")
    {
        if (result.IsSuccess)
        {
            return Serialize(new { ok = true, message = successMessage });
        }

        throw new McpException($"{result.Error!.Code}: {result.Error.Message}");
    }
}
