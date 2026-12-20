using System.Text.Json.Nodes;
using Asp.Versioning.OpenApi;
using Asp.Versioning.OpenApi.Transformers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using MovieAPI.Contracts.DTOs;
using MovieAPI.Core.Errors;
using MovieAPI.Presentation;
using MovieAPI.Presentation.Controllers;

namespace MovieAPI;

internal static class MovieDocumentation
{
    private const string RulesPath = "/docs/business-rules";
    private const string ValidatorDiagram = "/docs/validator-lifetimes.svg";
    private const string WriteDiagram = "/docs/write-path.svg";
    private const string RefreshDiagram = "/docs/review-refresh.svg";

    public static void Configure(VersionedOpenApiOptions options)
    {
        // Versioned documents need the controller XML comments registered explicitly.
        var comments = new ControllerComments();
        options.Document.AddOperationTransformer(comments);
        options.Document.AddDocumentTransformer(comments);
        options.Document.AddSchemaTransformer(DescribeMovieInputAsync);
        options.Document.AddOperationTransformer(DescribeBearerAuthenticationAsync);
        options.Document.AddOperationTransformer(DescribeOperationAsync);
        options.Document.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "Movie API";
            document.Info.Description = $"[Project map](/docs/project-map.html) · [Developer guides · How to add a business rule](/docs/add-business-rule.html) · [Business rules and test plan]({RulesPath}) · [Architecture]({RulesPath}#architecture) · [Validation and business rules]({RulesPath}#fields) · [Error handling]({RulesPath}#errors) · [Write sequence diagram]({RulesPath}#write-path)" +
                                        $" · [Review refresh diagram]({RulesPath}#review-refresh) · [Why SQL Server ranks reviews]({RulesPath}#review-policy) · [Implementation documentation]({RulesPath}#implementation)";
            if (document.Info.Version == "2.0")
                document.Info.Description = $"""
                    {document.Info.Description} · [Report calculations]({RulesPath}#reports)

                    <details>
                    <summary>How two requests share singleton validators</summary>
                    <p>Each request has its own unit of work and change tracker. Both pass their edits to the same two validators. <a href="{ValidatorDiagram}">View full size</a></p>
                    <a href="{ValidatorDiagram}"><img src="{ValidatorDiagram}" alt="Separate change frontiers for movies 42 and 87 feed the same singleton validators." /></a>
                    </details>

                    <details>
                    <summary>How a movie PATCH works · Interception, unit of work and business rules</summary>
                    <p>MoviePatchMapper converts JSON Patch to typed replacements. The interceptor routes the call to ServiceTransaction, which asks the unit of work to run MovieService inside a transaction. ValidationService checks the written fields. After EF writes the changes, BusinessRuleValidator checks the saved cast and budget. The unit of work reports both limit errors together and rolls back a rejected write. <a href="{WriteDiagram}">View full size</a></p>
                    <a href="{WriteDiagram}"><img src="{WriteDiagram}" alt="Movie PATCH sequence showing commit on success and rollback on a business rule exception." /></a>
                    </details>

                    <details>
                    <summary>How the background service and unit of work share review refresh</summary>
                    <p>A new review needs an immediate update. A film can also cross the age threshold without a write. Both paths call ReviewRefresh.ApplyAsync. Services calculates the limit from the stored settings and the UTC year. SQL Server ranks reviews and updates visibility in the same transaction. <a href="{RefreshDiagram}">View full size</a></p>
                    <a href="{RefreshDiagram}"><img src="{RefreshDiagram}" alt="API writes refresh affected movies before commit. The scheduled worker checks all movies with reviews in a separate transaction. Both apply the same limits and SQL ranking." /></a>
                    </details>
                    """;
            return Task.CompletedTask;
        });
    }

    private sealed class ControllerComments() : XmlCommentsTransformer(
        Path.ChangeExtension(typeof(MoviesV2Controller).Assembly.Location, ".xml"))
    {
        public override Task TransformAsync(OpenApiDocument document,
            OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
        {
            // Swagger UI displays each tag description above the controller's operations.
            if (document.Tags is null) return Task.CompletedTask;
            var actions = context.DescriptionGroups.SelectMany(group => group.Items)
                .Select(item => item.ActionDescriptor).OfType<ControllerActionDescriptor>();
            foreach (var tag in document.Tags)
            {
                var action = actions.FirstOrDefault(a => a.ControllerName == tag.Name);
                if (action is null) continue;

                // Movies shares a controller across versions. V3 exposes only its lookup.
                var controller = action.ControllerTypeInfo.AsType();
                tag.Description = document.Info.Version == "3.0" && controller == typeof(MoviesV2Controller)
                    ? Documentation.GetRemarks(controller)
                    : Documentation.GetSummary(controller);
            }
            return Task.CompletedTask;
        }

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

    private static Task DescribeMovieInputAsync(OpenApiSchema schema,
        OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        if ((type != typeof(MovieCreateDTO) && type != typeof(MovieUpdateDTO)) || schema.Properties is null)
            return Task.CompletedTask;

        // Missing value types default to zero, which fails the range checks.
        schema.Required ??= new HashSet<string>();
        schema.Required.UnionWith(["title", "year", "duration"]);
        foreach (var (name, property) in schema.Properties)
        {
            if (property is not OpenApiSchema field) continue;
            field.Description = name switch
            {
                "title" => "**Required** · Unique movie title",
                "year" => "**Required** · Release year",
                "duration" => "**Required** · Running time in seconds",
                "defaultMinimumAge" => type == typeof(MovieCreateDTO)
                    ? "**Optional** · Minimum age from 0 to 99. Defaults to 18. Zero means all ages."
                    : "**Optional** · Minimum age from 0 to 99. Omit to keep the current default.",
                "ageOverrides" => "**Optional** · One minimum age per two-letter viewing country. Send [] to remove all overrides. Omit to preserve existing values.",
                "country" => type == typeof(MovieCreateDTO)
                    ? "**Optional** · Production country. Text is trimmed. An empty string stays empty."
                    : "**Optional** · Omit or send null to clear the country. Text is trimmed. An empty string stays empty.",
                "genreId" => "**Optional** if you supply genre. Use an existing genre ID.",
                "genre" => "**Optional** if you supply genreId. Use an existing genre name.",
                "synopsis" => "**Optional group** · Include all four detail fields or omit all four.",
                "languageId" => "**Optional group** · Existing language ID",
                "budgetAmount" => "**Optional group** · Amount in the selected currency",
                "currencyId" => "**Optional group** · Existing currency ID",
                _ => field.Description
            };
        }
        return Task.CompletedTask;
    }

    private static Task DescribeBearerAuthenticationAsync(OpenApiOperation operation,
        OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any() || !metadata.OfType<IAuthorizeData>().Any())
            return Task.CompletedTask;

        // Declare the scheme only in documents that have a protected operation.
        const string bearer = JwtBearerDefaults.AuthenticationScheme;
        var document = context.Document ?? throw new InvalidOperationException("Missing OpenAPI document.");
        var jwt = context.ApplicationServices.GetRequiredService<IConfiguration>().GetSection("JwtSettings");
        var login = jwt["Mode"] == "Remote" ? $"{jwt["Issuer"]!.TrimEnd('/')}/api/auth/login" : "/api/auth/login";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes.TryAdd(bearer, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = $"Paste the token from POST {login} without quotes or the Bearer prefix."
        });

        // An HTTP bearer requirement has no OAuth scopes. Swagger UI supplies the prefix.
        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(bearer, document)] = []
        });
        return Task.CompletedTask;
    }

    private static Task DescribeOperationAsync(OpenApiOperation operation,
        OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description.ParameterDescriptions.Any(p => p.Type == typeof(MovieCreateDTO)) &&
            operation.RequestBody?.Content is { } contentTypes)
        {
            foreach (var media in contentTypes.Values)
            {
                media.Examples = new Dictionary<string, IOpenApiExample>
                {
                    ["Movie only"] = new OpenApiExample
                    {
                        Value = JsonNode.Parse("""
                            { "title": "The Lantern Keeper", "year": 2025, "duration": 5400, "genre": "Drama" }
                            """)
                    },
                    ["Movie with optional details"] = new OpenApiExample
                    {
                        Value = JsonNode.Parse("""
                            {
                              "title": "Midnight Crossing", "year": 2026, "duration": 6000,
                              "genre": "Drama", "country": "Sweden",
                              "synopsis": "Two strangers meet on the last ferry of the season.",
                              "languageId": 1, "budgetAmount": 500000, "currencyId": 1
                            }
                            """)
                    }
                };
            }
        }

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

            if (status == "404" && context.Description.ActionDescriptor is ControllerActionDescriptor action &&
                action.MethodInfo.DeclaringType == typeof(ReviewsV2Controller) &&
                action.MethodInfo.Name == nameof(ReviewsV2Controller.GetReviewById))
            {
                json.Examples = new Dictionary<string, IOpenApiExample>
                {
                    ["Archived"] = ReviewProblem(ReviewsV2Controller.ArchivedCode,
                        ApiMessages.ReviewArchivedTitle, ApiMessages.ReviewArchived),
                    ["Missing"] = ReviewProblem(ReviewsV2Controller.NotFoundCode,
                        ApiMessages.ResourceNotFoundTitle, ErrorMessages.ReviewNotFound)
                };
            }
        }

        if (responses.TryGetValue("406", out var response406) && response406 is OpenApiResponse error)
            error.Description = ApiMessages.ResponseFormatNotSupported;
        return Task.CompletedTask;
    }

    private static OpenApiExample ReviewProblem(string code, string title, string detail) => new()
    {
        Value = new JsonObject { ["status"] = 404, ["title"] = title, ["detail"] = detail, ["code"] = code }
    };

    private static void DescribeMoviePatch(OpenApiMediaType patch)
    {
        // The default JSON Patch schema also offers operations the patch mapper rejects.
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

        foreach (var page in new[] { "project-map", "add-business-rule", "unit-of-work", "change-frontier", "rule-expressions", "review-visibility" })
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Documentation", $"{page}.html");
            app.MapGet($"/docs/{page}.html", () => Results.File(file, "text/html; charset=utf-8")).ExcludeFromDescription();
        }

        app.MapGet("/docs/guides.css", () => Results.File(
            Path.Combine(AppContext.BaseDirectory, "Documentation", "guides.css"), "text/css; charset=utf-8"))
            .ExcludeFromDescription();

        foreach (var diagram in new[] { ValidatorDiagram, WriteDiagram, RefreshDiagram })
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Documentation", Path.GetFileName(diagram));
            app.MapGet(diagram, () => Results.File(file, "image/svg+xml")).ExcludeFromDescription();
        }

        app.UseSwaggerUI(options =>
        {
            // Show field descriptions when the user opens the Schema tab.
            options.DefaultModelExpandDepth(2);
            foreach (var version in app.DescribeApiVersions())
                options.SwaggerEndpoint($"../openapi/{version.GroupName}.json", $"Movie API {version.GroupName}");
        });
    }
}
