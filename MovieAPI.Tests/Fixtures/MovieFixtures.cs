using MovieAPI.Core.Models;

namespace MovieAPI.Tests.Fixtures;

// Build the entity graph in memory. DatabaseFixture decides what to save.
internal sealed class MovieFixtures
{
    public const string DefaultDataset = "Default";

    private readonly Genre genre = new() { Name = "Drama" };
    private readonly IReadOnlyDictionary<string, Person> people;
    private readonly Dictionary<string, ReviewRow> reviews = new(StringComparer.OrdinalIgnoreCase);
    private readonly ReviewPair[] pairs;
    private int movieNumber;
    private MovieCatalog? catalog;
    private MovieCatalog Catalog => catalog ??= new MovieCatalog(people);

    public MovieFixtures() : this(FixtureReader.Load<PersonRow>(), FixtureReader.Load<ReviewRow>(),
        FixtureReader.Load<ReviewPair>()) { }

    internal MovieFixtures(IEnumerable<PersonRow> persons, IEnumerable<ReviewRow> samples,
        IEnumerable<ReviewPair> assignments)
    {
        people = PersonRow.Index(persons);
        foreach (var row in samples)
        {
            if (string.IsNullOrWhiteSpace(row.ReviewKey))
                throw new InvalidDataException("Reviews.txt contains an empty ReviewKey.");
            if (!reviews.TryAdd(row.ReviewKey, row))
                throw new InvalidDataException($"Reviews.txt contains duplicate ReviewKey '{row.ReviewKey}'.");
        }

        pairs = assignments.OrderBy(pair => pair.ReviewKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(pair => pair.PersonKey, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var pair in pairs)
        {
            if (string.IsNullOrWhiteSpace(pair.Dataset))
                throw new InvalidDataException("ReviewPairs.txt contains an empty Dataset.");
            if (!reviews.ContainsKey(pair.ReviewKey))
                throw new InvalidDataException($"ReviewPairs.txt references ReviewKey '{pair.ReviewKey}' missing from Reviews.txt.");
            if (!people.ContainsKey(pair.PersonKey))
                throw new InvalidDataException($"ReviewPairs.txt references PersonKey '{pair.PersonKey}' missing from Persons.txt.");
        }
    }

    public Person[] CreateReviewers(int count) =>
        First(people.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray(), count, "Persons.txt")
            .Select(key => people[key]).ToArray();

    public Person GetPerson(string personKey) =>
        people.TryGetValue(personKey, out var person)
            ? person
            : throw new InvalidDataException($"Persons.txt has no PersonKey '{personKey}'.");

    public Review CreateReview(string reviewKey, string? personKey = null, string dataset = DefaultDataset)
    {
        if (!reviews.TryGetValue(reviewKey, out var row))
            throw new InvalidDataException($"Reviews.txt has no ReviewKey '{reviewKey}'.");

        return row.CreateReview(GetPerson(personKey ?? DefaultPersonKey(reviewKey, dataset)));
    }

    public List<Review> CreateReviews(string dataset, int? reviewCount = null)
    {
        var selected = PairsFor(dataset);
        var rows = First(selected, reviewCount ?? selected.Length, $"Dataset '{dataset}' in ReviewPairs.txt");
        return rows.Select(pair => CreateReview(pair.ReviewKey, pair.PersonKey)).ToList();
    }

    public MovieMetadata CreateMovie(int reviewCount = 0, string? movieKey = null) =>
        CreateMovie(DefaultDataset, reviewCount, movieKey);

    public MovieMetadata CreateMovie(string dataset, int? reviewCount = null, string? movieKey = null)
    {
        var reviews = CreateReviews(dataset, reviewCount);
        var movie = movieKey is null ? CreateMinimalMovie() : Catalog.Create(movieKey);
        movie.Reviews = reviews;
        return movie;
    }

    public MovieMetadata[] CreateMovies(string dataset, int? movieCount = null)
    {
        var rows = Catalog.SelectDataset(dataset);
        return First(rows, movieCount ?? rows.Length, $"Dataset '{dataset}' in MovieDatasets.txt")
            .Select(row => CreateMovie(row.ReviewDataset, row.ReviewCount, row.MovieKey)).ToArray();
    }

    // Review-only tests can start with a movie that has no cast or extra people.
    private MovieMetadata CreateMinimalMovie() => new()
    {
        Title = $"Test movie {++movieNumber}",
        Year = 2024,
        Duration = 6000,
        Genre = genre
    };

    private ReviewPair[] PairsFor(string dataset)
    {
        var selected = pairs.Where(pair => string.Equals(pair.Dataset, dataset, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (selected.Length == 0)
            throw new InvalidDataException($"ReviewPairs.txt has no dataset '{dataset}'.");
        return selected;
    }

    private string DefaultPersonKey(string reviewKey, string dataset)
    {
        var matches = PairsFor(dataset).Where(pair => string.Equals(pair.ReviewKey, reviewKey, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.PersonKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"Dataset '{dataset}' has {matches.Length} reviewers for '{reviewKey}'. Specify personKey.");
        return matches[0];
    }

    private static IEnumerable<T> First<T>(T[] samples, int count, string file)
    {
        if (count < 0 || count > samples.Length)
            throw new ArgumentOutOfRangeException(nameof(count), count, $"{file} has {samples.Length} samples.");
        return samples.Take(count);
    }
}
