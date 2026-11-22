using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace SharpNote.Host.Hosting;

internal static class OpenApiExtensions
{
    public static IServiceCollection AddSharpNoteOpenApi(this IServiceCollection services)
        => services.AddOpenApi(options => options.AddSchemaTransformer(DescribeProblemExtensions));

    // ProblemDetails.Extensions is serialized but invisible to the schema. Every error response
    // must carry code and traceId, so they are documented once here.
    private static Task DescribeProblemExtensions(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type == typeof(ProblemDetails))
        {
            schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
            schema.Properties["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
        }

        return Task.CompletedTask;
    }
}
