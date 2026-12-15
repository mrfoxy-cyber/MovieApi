namespace MovieAPI;

internal static class MovieDocumentation
{
    private const string RulesPath = "/docs/business-rules";
    private static readonly string[] Versions = ["v2", "v3"];

    public static void AddMovieDocumentation(this IServiceCollection services)
    {
        foreach (var version in Versions)
        {
            services.AddOpenApi(version, options => options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "Movie API";
                document.Info.Description = $"[Business rules and test plan]({RulesPath})";
                return Task.CompletedTask;
            }));
        }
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
