using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation;

public static class MovieJson
{
    // Let the service check the route target, then run annotations and cross-field checks
    // together. MVC still handles malformed JSON and missing request bodies.
    public static IMvcBuilder AddMovieWriteValidation(this IMvcBuilder builder) =>
        builder.AddMvcOptions(options =>
        {
            Type[] requests = [typeof(MovieCreateDTO), typeof(MovieUpdateDTO), typeof(MovieDetailsUpdateDTO), typeof(ReviewCreateDTO)];
            foreach (var request in requests)
                options.ModelMetadataDetailsProviders.Add(new SuppressChildValidationMetadataProvider(request));
        });

    // Keep the v2 field order and omit absent notices for both movie responses and nested report rows.
    public static IMvcBuilder AddMovieJson(this IMvcBuilder builder) =>
        builder.AddJsonOptions(options =>
        {
            var json = options.JsonSerializerOptions;
            json.TypeInfoResolver = json.TypeInfoResolver!.WithAddedModifier(info =>
            {
                if (info.Type != typeof(MovieDTO)) return;
                foreach (var property in info.Properties)
                {
                    switch (property.Name)
                    {
                        case "reviewLimitNotice": property.ShouldSerialize = (_, value) => value != null; break;
                        case "actors": property.Order = 1; break;
                        case "reviews": property.Order = 2; break;
                    }
                }
            });
        });
}
