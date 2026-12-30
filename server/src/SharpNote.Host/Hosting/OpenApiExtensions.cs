using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace SharpNote.Host.Hosting;

internal static class OpenApiExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteOpenApi() =>
            services.AddOpenApi(options =>
            {
                options.AddDocumentTransformer(AddBearerSecurityScheme);
                options.AddDocumentTransformer(SortDocumentPaths);
                options.AddOperationTransformer(AddBearerSecurityRequirement);
                options.AddSchemaTransformer(DescribeProblemExtensions);
                options.AddSchemaTransformer(NormalizeNumericSchemas);
            });
    }

    private static Task AddBearerSecurityScheme(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[JwtBearerDefaults.AuthenticationScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "JWT bearer access token.",
        };

        return Task.CompletedTask;
    }

    private static Task SortDocumentPaths(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (document.Paths is not { Count: > 1 })
        {
            return Task.CompletedTask;
        }

        var sorted = new OpenApiPaths();
        foreach (var (key, value) in document.Paths.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            sorted.Add(key, value);
        }

        document.Paths = sorted;
        return Task.CompletedTask;
    }

    private static Task AddBearerSecurityRequirement(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            return Task.CompletedTask;
        }

        operation.Security ??= [];
        operation.Security.Add(
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(JwtBearerDefaults.AuthenticationScheme, context.Document)] = [],
            }
        );

        return Task.CompletedTask;
    }

    // ProblemDetails.Extensions is serialized but invisible to the schema. Every error response
    // must carry code and traceId, so they are documented once here.
    private static Task DescribeProblemExtensions(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (context.JsonTypeInfo.Type == typeof(ProblemDetails))
        {
            schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
            schema.Properties["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
        }

        return Task.CompletedTask;
    }

    private static Task NormalizeNumericSchemas(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (schema.Type is { } type && (type.HasFlag(JsonSchemaType.Integer) || type.HasFlag(JsonSchemaType.Number)))
        {
            schema.Type = type & ~JsonSchemaType.String;
        }

        return Task.CompletedTask;
    }
}
