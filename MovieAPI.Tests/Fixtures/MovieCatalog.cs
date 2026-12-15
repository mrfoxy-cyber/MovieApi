using MovieAPI.Core.Models;

namespace MovieAPI.Tests.Fixtures;

// Each test shares lookup entities and actors, but every movie owns its details and budget.
internal sealed class MovieCatalog
{
    private readonly Dictionary<string, MovieRow> movies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Genre> genres = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Languages> languages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Currencies> currencies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Actor>> cast = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILookup<string, MovieDatasetRow> datasets;

    public MovieCatalog(IReadOnlyDictionary<string, Person> people)
        : this(people, FixtureReader.Load<MovieRow>(), FixtureReader.Load<MovieDatasetRow>(),
            FixtureReader.Load<MovieCastRow>()) { }

    internal MovieCatalog(IReadOnlyDictionary<string, Person> people, IEnumerable<MovieRow> films,
        IEnumerable<MovieDatasetRow> groups, IEnumerable<MovieCastRow> roles)
    {
        foreach (var row in films)
        {
            if (string.IsNullOrWhiteSpace(row.MovieKey) || !movies.TryAdd(row.MovieKey, row))
                throw new InvalidDataException($"Movies.txt has a missing or duplicate MovieKey '{row.MovieKey}'.");
            genres.TryAdd(row.Genre, new Genre { Name = row.Genre });
            languages.TryAdd(row.Language, new Languages { Name = row.Language });
            currencies.TryAdd(row.Currency, new Currencies { Name = row.Currency });
            cast.Add(row.MovieKey, []);
        }

        datasets = groups.OrderBy(row => row.MovieKey, StringComparer.OrdinalIgnoreCase)
            .ToLookup(row => row.Dataset, StringComparer.OrdinalIgnoreCase);
        foreach (var dataset in datasets)
        {
            if (string.IsNullOrWhiteSpace(dataset.Key))
                throw new InvalidDataException("MovieDatasets.txt contains an empty Dataset.");
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in dataset)
            {
                if (!movies.ContainsKey(row.MovieKey) || !keys.Add(row.MovieKey))
                    throw new InvalidDataException($"MovieDatasets.txt has an unknown or duplicate MovieKey '{row.MovieKey}' in '{dataset.Key}'.");
            }
        }

        var actors = new Dictionary<string, Actor>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            if (!cast.TryGetValue(role.MovieKey, out var members))
                throw new InvalidDataException($"MovieCast.txt references unknown MovieKey '{role.MovieKey}'.");
            if (!people.TryGetValue(role.PersonKey, out var person))
                throw new InvalidDataException($"MovieCast.txt references unknown PersonKey '{role.PersonKey}'.");
            actors.TryAdd(role.PersonKey, new Actor { Person = person });
            var actor = actors[role.PersonKey];
            if (members.Contains(actor))
                throw new InvalidDataException($"MovieCast.txt repeats '{role.PersonKey}' for '{role.MovieKey}'.");
            members.Add(actor);
        }
    }

    public MovieDatasetRow[] SelectDataset(string dataset)
    {
        if (!datasets.Contains(dataset))
            throw new InvalidDataException($"MovieDatasets.txt has no dataset '{dataset}'.");
        return datasets[dataset].ToArray();
    }

    public MovieMetadata Create(string movieKey)
    {
        if (!movies.TryGetValue(movieKey, out var row))
            throw new InvalidDataException($"Movies.txt has no MovieKey '{movieKey}'.");

        return new MovieMetadata
        {
            Title = row.Title,
            Year = row.Year,
            Duration = row.Duration,
            Country = string.IsNullOrWhiteSpace(row.Country) ? null : row.Country,
            Genre = genres[row.Genre],
            Actors = cast[movieKey].ToList(),
            Details = new MovieDetails
            {
                Synopsis = row.Synopsis,
                Language = languages[row.Language],
                Budget = new Budget { Amount = row.BudgetAmount, Currency = currencies[row.Currency] }
            }
        };
    }
}
