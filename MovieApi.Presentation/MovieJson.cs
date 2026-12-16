using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation;

public static class MovieJson
{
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
