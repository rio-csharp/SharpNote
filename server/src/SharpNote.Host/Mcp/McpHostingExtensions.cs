using SharpNote.Host.Authentication;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Mcp;

internal static class McpHostingExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteMcp()
        {
            services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new() { Name = "SharpNote", Version = "1.0.0" };
                    options.ServerInstructions =
                        "SharpNote personal knowledge base. Prefer Markdown tools (export_page_markdown / import_page_markdown) for reading and writing page content, and use search_notes or get_notebook_page_tree to discover pages.";
                })
                .WithHttpTransport()
                .WithToolsFromAssembly()
                .WithResourcesFromAssembly()
                .WithPromptsFromAssembly();

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication MapSharpNoteMcp()
        {
            app.MapMcp("/mcp").RequireCors(CorsExtensions.McpPolicy).RequireAuthorization(McpAuthenticationDefaults.ReadPolicy);
            return app;
        }
    }
}
