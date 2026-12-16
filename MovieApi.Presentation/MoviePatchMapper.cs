using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Contracts.DTOs;

namespace MovieAPI.Presentation;

public static class MoviePatchMapper
{
    public static MoviePatch Map(JsonPatchDocument<MovieDTO> document)
    {
        var normalized = new JsonPatchDocument<MovieDTO>([], document.SerializerOptions);
        var supplied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var operation in document.Operations)
        {
            var path = operation.path;
            switch (path?.ToLowerInvariant())
            {
                case "/title":
                case "/year":
                case "/duration":
                case "/country":
                case "/genre":
                case "/genreid":
                case "/movie/title":
                case "/movie/year":
                case "/movie/duration":
                case "/movie/country":
                case "/movie/genre":
                case "/movie/genreid":
                case "/synopsis":
                case "/languageid":
                case "/budgetamount":
                case "/currencyid":
                case "/details/synopsis":
                case "/details/languageid":
                case "/details/budgetamount":
                case "/details/currencyid":
                    break;
                default:
                    return new MoviePatch { InputError = "The requested movie field cannot be patched." };
            }

            if (operation.op != "replace")
                return new MoviePatch { InputError = "Use replace with an individual field." };

            var field = path[path.LastIndexOf('/')..];
            supplied.Add(field[1..]);
            normalized.Operations.Add(new(operation.op, field, operation.from, operation.value));
        }

        // Replace is independent of the old value. Use the original serializer and operation order
        // for conversions, including repeated flat and nested paths targeting the same field.
        var values = new MovieDTO();
        string? error = null;
        normalized.ApplyTo(values, failure => error = failure.ErrorMessage);
        Replacement<T>? Read<T>(string field, T value) => supplied.Contains(field) ? new(value) : null;
        return new MoviePatch
        {
            InputError = error,
            Title = Read(nameof(values.Title), values.Title),
            Year = Read(nameof(values.Year), values.Year),
            Duration = Read(nameof(values.Duration), values.Duration),
            Country = Read(nameof(values.Country), values.Country),
            Genre = Read(nameof(values.Genre), values.Genre),
            GenreId = Read(nameof(values.GenreId), values.GenreId),
            Synopsis = Read(nameof(values.Synopsis), values.Synopsis),
            LanguageId = Read(nameof(values.LanguageId), values.LanguageId),
            CurrencyId = Read(nameof(values.CurrencyId), values.CurrencyId),
            BudgetAmount = Read(nameof(values.BudgetAmount), values.BudgetAmount)
        };
    }
}
