using System.Text.Json.Nodes;
using Asp.Versioning.OpenApi;
using Asp.Versioning.OpenApi.Transformers;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using MovieAPI.Core.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Presentation.Controllers;

namespace MovieAPI;

internal static class MovieDocumentation
{
    private const string RulesPath = "/docs/business-rules";

    public static void Configure(VersionedOpenApiOptions options)
    {
        // Versioned documents need the controller XML comments registered explicitly.
        options.Document.AddOperationTransformer(new ControllerComments());
        options.Document.AddOperationTransformer(DescribeOperationAsync);
        options.Document.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "Movie API";
            document.Info.Description = $"[Business rules and test plan]({RulesPath})";
            return Task.CompletedTask;
        });
    }

    private sealed class ControllerComments() : XmlCommentsTransformer(
        Path.ChangeExtension(typeof(MoviesV2Controller).Assembly.Location, ".xml"))
    {
        public override async Task TransformAsync(OpenApiOperation operation,
            OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
        {
            await base.TransformAsync(operation, context, cancellationToken);

            // OpenAPI describes the body separately from route and query parameters.
            if (operation.RequestBody is not OpenApiRequestBody body) return;
            var input = context.Description.ParameterDescriptions.FirstOrDefault(p => p.Source == BindingSource.Body);
            if (input?.ParameterDescriptor is ControllerParameterDescriptor parameter)
                body.Description ??= Documentation.GetParameterDescription(parameter.ParameterInfo.Member, parameter.Name);
        }
    }

    private static Task DescribeOperationAsync(OpenApiOperation operation,
        OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description.ParameterDescriptions.Any(p => p.Type == typeof(JsonPatchDocument<MovieDTO>)) &&
            operation.RequestBody?.Content?.TryGetValue("application/json-patch+json", out var patch) == true)
            DescribeMoviePatch(patch);

        if (operation.Responses is not { } responses) return Task.CompletedTask;

        // Swagger UI uses the first advertised format for Accept. DTOs cannot be written as text/plain.
        foreach (var (status, response) in responses)
        {
            if (response.Content is not { } content || !content.TryGetValue("application/json", out var json))
                continue;

            content.Clear();
            content[status.StartsWith('2') ? "application/json" : "application/problem+json"] = json;
        }

        if (responses.TryGetValue("406", out var response406) && response406 is OpenApiResponse error)
            error.Description = ErrorMessages.ResponseFormatNotSupported;
        return Task.CompletedTask;
    }

    private static void DescribeMoviePatch(OpenApiMediaType patch)
    {
        // The default JSON Patch schema also offers operations the movie service rejects.
        patch.Schema = new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string> { "op", "path", "value" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["op"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("replace")] },
                    ["path"] = new OpenApiSchema { Type = JsonSchemaType.String },
                    ["value"] = new OpenApiSchema()
                }
            }
        };
        patch.Example = JsonNode.Parse("""
            [
              { "op": "replace", "path": "/movie/year", "value": 2026 }
            ]
            """);
    }

    public static void MapMovieDocumentation(this WebApplication app)
    {
        // The versioning package shares initialization state across document names.
        // Serialize only OpenAPI generation so simultaneous first requests cannot mix V2 and V3.
        var generation = new SemaphoreSlim(1, 1);
        app.MapOpenApi().WithDocumentPerVersion().AddEndpointFilter(async (context, next) =>
        {
            await generation.WaitAsync(context.HttpContext.RequestAborted);
            try { return await next(context); }
            finally { generation.Release(); }
        });

        app.MapGet(RulesPath, () => Results.File(
            Path.Combine(AppContext.BaseDirectory, "BusinessRules.html"), "text/html; charset=utf-8"))
            .ExcludeFromDescription();

        app.UseSwaggerUI(options =>
        {
            foreach (var version in app.DescribeApiVersions())
                options.SwaggerEndpoint($"../openapi/{version.GroupName}.json", $"Movie API {version.GroupName}");
        });
    }
}
