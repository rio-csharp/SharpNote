using ModelContextProtocol.Server;
using SharpNote.Application.Tools;
using SharpNote.Host.Authentication;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Mcp;

internal static class McpHostingExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteMcp()
        {
            var mcpTools = SharpNoteToolRegistry
                .Descriptors.Select(descriptor =>
                    McpServerTool.Create(
                        descriptor.Method,
                        request => ActivatorUtilities.CreateInstance(request.Services!, descriptor.Method.DeclaringType!),
                        new McpServerToolCreateOptions
                        {
                            Name = descriptor.Name,
                            Description = descriptor.Description,
                            ReadOnly = descriptor.ReadOnly,
                            Idempotent = descriptor.Idempotent,
                            Destructive = descriptor.Destructive,
                            SerializerOptions = SharpNoteToolRegistry.ToolSerializerOptions,
                        }
                    )
                )
                .ToArray();

            services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new() { Name = "SharpNote", Version = "1.0.0" };
                    options.ServerInstructions = SharpNoteToolRegistry.ToolInstructions;
                })
                .WithHttpTransport()
                .WithTools(mcpTools)
                .WithResourcesFromAssembly()
                .WithPromptsFromAssembly();

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication MapSharpNoteMcp()
        {
            app.MapMcp("/mcp")
                .RequireCors(CorsExtensions.McpPolicy)
                .RequireAuthorization(McpAuthenticationDefaults.ReadPolicy)
                .RequireRateLimiting(RateLimiterExtensions.McpPolicy);
            return app;
        }
    }
}
