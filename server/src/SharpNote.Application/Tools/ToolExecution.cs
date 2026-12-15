using System.Text.Json;
using SharpNote.Application.Auth;
using SharpNote.Application.Common;

namespace SharpNote.Application.Tools;

public static class ToolExecution
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static void RequireWriteScope(IToolScopeAccessor scopeAccessor) => RequireScope(scopeAccessor, AuthClaims.McpWriteScope);

    public static void RequireManageScope(IToolScopeAccessor scopeAccessor) => RequireScope(scopeAccessor, AuthClaims.McpManageScope);

    private static void RequireScope(IToolScopeAccessor scopeAccessor, string scope)
    {
        if (!scopeAccessor.HasScope(scope))
        {
            throw new ToolExecutionException($"insufficient_scope: This operation requires '{scope}' permission.");
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public static T Unwrap<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return result.Value!;
        }

        throw new ToolExecutionException($"{result.Error!.Code}: {result.Error.Message}");
    }

    public static string UnwrapToJson<T>(Result<T> result) => Serialize(Unwrap(result));

    public static string UnwrapUnit(Result result, string successMessage = "ok")
    {
        if (result.IsSuccess)
        {
            return Serialize(new { ok = true, message = successMessage });
        }

        throw new ToolExecutionException($"{result.Error!.Code}: {result.Error.Message}");
    }
}
