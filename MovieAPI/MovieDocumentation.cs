using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using MovieAPI.Core.Errors;

namespace MovieAPI;

internal static class MovieDocumentation
{
    private const string RulesPath = "/docs/business-rules";
    private static readonly string[] Versions = ["v2", "v3"];

    public static void AddMovieDocumentation(this IServiceCollection services)
    {
        foreach (var version in Versions)
        {
            services.AddOpenApi(version, options =>
            {
                options.AddOperationTransformer(DescribeResponsesAsync);
                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info.Title = "Movie API";
                    document.Info.Description = $"[Business rules and test plan]({RulesPath})";
                    return Task.CompletedTask;
                });
            });
        }
    }

    private static async Task DescribeResponsesAsync(OpenApiOperation operation,
        OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.Responses is not { } responses) return;

        // Swagger UI uses the first advertised format for Accept. DTOs cannot be written as text/plain.
        foreach (var (status, response) in responses)
        {
            if (response.Content is not { } content || !content.TryGetValue("application/json", out var json))
                continue;

            content.Clear();
            content[status.StartsWith('2') ? "application/json" : "application/problem+json"] = json;
        }

        responses.TryAdd("406", new OpenApiResponse
        {
            Description = ErrorMessages.ResponseFormatNotSupported,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/problem+json"] = new()
                {
                    Schema = await context.GetOrCreateSchemaAsync(typeof(ProblemDetails), cancellationToken: cancellationToken)
                }
            }
        });
    }

    public static void MapMovieDocumentation(this WebApplication app)
    {
        app.MapGet(RulesPath, () => Results.File(
            Path.Combine(AppContext.BaseDirectory, "BusinessRules.html"), "text/html; charset=utf-8"))
            .ExcludeFromDescription();

        app.UseSwaggerUI(options =>
        {
            foreach (var version in Versions)
                options.SwaggerEndpoint($"../openapi/{version}.json", $"Movie API {version}");
        });
    }
}
