using Microsoft.Extensions.Options;
using SharpNote.Application.Ai;

namespace SharpNote.Infrastructure.Ai;

public sealed class AiOptionsPostConfigure : IPostConfigureOptions<AiOptions>
{
    private readonly Func<string, string?> _getEnvironmentVariable;

    public AiOptionsPostConfigure()
        : this(Environment.GetEnvironmentVariable) { }

    internal AiOptionsPostConfigure(Func<string, string?> getEnvironmentVariable)
    {
        _getEnvironmentVariable = getEnvironmentVariable;
    }

    public void PostConfigure(string? name, AiOptions options)
    {
        options.ApiKey = ResolveEnvironmentVariable(options.ApiKey);
    }

    private string ResolveEnvironmentVariable(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "";

        var trimmed = value.Trim();
        if (trimmed.StartsWith("${", StringComparison.Ordinal) && trimmed.EndsWith('}') && trimmed.Length > 3)
        {
            var variableName = trimmed[2..^1].Trim();
            if (!string.IsNullOrEmpty(variableName))
            {
                return _getEnvironmentVariable(variableName) ?? "";
            }
        }

        return value;
    }
}
